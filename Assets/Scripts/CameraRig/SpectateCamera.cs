using Downhill.Controls;
using Downhill.Menus;
using Downhill.Networking;
using Downhill.Replay;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.Settings;
using Downhill.Sound;
using UnityEngine;

namespace Downhill.CameraRig
{
    /// <summary>
    /// Watching a teammate who is still on the way, for a player waiting in camp. It only borrows this machine's camera:
    /// their body stays where it is with its controls at rest, as behind any menu, and nothing is sent. Their ears stay
    /// with it too (see Ears). Moving, a menu or any change in who is where ends it. NetworkRun adds this to itself.
    /// </summary>
    [DefaultExecutionOrder(90)] // after everyone has moved and the run's screens have opened or closed, but before the weather looks where the camera is
    public class SpectateCamera : MonoBehaviour
    {
        const float InCar = 8f, InCarHeight = 3.5f, OnFoot = 4.5f, OnFootHeight = 1.6f; // metres behind and above
        const float Clearance = 0.6f, Nearest = 1.5f;

        public NetworkRun run;

        static SpectateCamera instance;
        /// <summary>This machine's camera is with a teammate, so whatever usually moves it must leave it alone.</summary>
        public static bool Watching => instance != null && instance.watched != PlayerRoster.Nobody;

        int watched = PlayerRoster.Nobody, stop, began;
        NetworkCar them, me;
        Vector3 from; // where our own player was
        Camera view;
        readonly MenuGate gate = new MenuGate();

        Vector3 last, velocity, heading;
        float distance;
        bool fresh;
        readonly JumpWatch jumps = new JumpWatch();

        string prompt;
        float nextPrompt;

        void OnEnable() => instance = this;

        void OnDisable()
        {
            Stop();
            if (instance == this) instance = null;
        }

        RunState State => run != null && run.IsSpawned && run.Run != null ? run.Run.state : null;

        /// <summary>Starts watching this player, or does nothing if that can't be.</summary>
        public static void Watch(int player)
        {
            if (instance != null) instance.Begin(player);
        }

        void Begin(int player)
        {
            var state = State;
            if (!WatchRules.CanWatch(state, run.LocalPlayer, player) || !Find(player, out them) || !Find(run.LocalPlayer, out me)) return;
            if (watched == PlayerRoster.Nobody)
            {
                view = Camera.main;
                if (view == null) return;
                from = me.VoicePoint;
                FirstPerson.Show(view, null); // or the body they leave behind would have no head. Whoever takes the view back asks again
                Ears.StayHere(view);
                DriverControls.SetMenuOpen(this, true);
                gate.Shut(); // whatever picked it is still held down
            }
            (watched, stop, began) = (player, state.stop, Time.frameCount);
            fresh = true;
            nextPrompt = 0f;
        }

        void Stop()
        {
            if (watched == PlayerRoster.Nobody) return;
            watched = PlayerRoster.Nobody;
            them = me = null;
            view = null;
            Ears.GoWithCamera();
            DriverControls.SetMenuOpen(this, false); // which still holds the controls until the end of this frame
        }

        bool Find(int player, out NetworkCar car)
        {
            car = null;
            var body = run.CarOf(player);
            return body != null && body.TryGetComponent(out car);
        }

        void Update()
        {
            if (watched == PlayerRoster.Nobody) return;
            if (!StillFine() || WantsBack()) { Stop(); return; }

            var others = WatchRules.Watchable(State, run.LocalPlayer);
            int number = DriverControls.NumberPressed(others.Count);
            if (number > 0 && others[number - 1] != watched) Begin(others[number - 1]);

            if (Time.unscaledTime < nextPrompt) return;
            nextPrompt = Time.unscaledTime + 0.25f;
            prompt = $"Watching {RunText.Player(watched)}{ToGo()}. Move to come back";
            if (others.Count > 1) prompt += $", or press 1-{others.Count} for someone else";
        }

        bool StillFine()
        {
            var state = State;
            // Continuing a saved season can give everyone other ids, so make sure they are still the same people.
            return Find(watched, out var theirs) && theirs == them && Find(run.LocalPlayer, out var mine) && mine == me
                && WatchRules.CanWatch(state, run.LocalPlayer, watched) && state.stop == stop && view != null
                && them != null && them.IsSpawned && me != null && me.IsSpawned
                && (me.VoicePoint - from).sqrMagnitude < WatchRules.Strayed * WatchRules.Strayed
                && !PauseMenu.Showing && !RunScreens.OnlyRunPage && CrashTheatre.OnScreen == null
                && !(run.Mountain != null && run.Mountain.GroundMissingAt(them.VoicePoint));
        }

        /// <summary>Read past DriverControls, which says that nothing is pressed while a menu, or this, has the controls.</summary>
        bool WantsBack()
        {
            var menu = MenuControls.Read();
            var walk = new OnFootControls();
#if ENABLE_INPUT_SYSTEM
            walk = ControlBindings.Driver.ReadOnFoot(DriverControls.CurrentGamepad, false);
#endif
            bool moves = WatchRules.Moves(walk.right, walk.forward, walk.jumpPressed, walk.usePressed);
            bool listening = gate.IsOpen(menu.held || moves);
            return listening && Time.frameCount > began && (moves || menu.cancelPressed || menu.startPressed);
        }

        string ToGo()
        {
            var layout = run.Mountain != null ? run.Mountain.Layout : null;
            if (layout == null || stop >= layout.Camps.Length) return "";
            return $", {TagRules.Distance((float)RouteProgress.ToGo(layout, stop, run.Mountain.ToMap(them.VoicePoint)))} from {RunText.Stop(stop)}";
        }

        void LateUpdate()
        {
            if (watched == PlayerRoster.Nobody || view == null || them == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var car = them.Aboard;
            Vector3 at = them.VoicePoint;
            fresh |= jumps.Tick((at - last).magnitude, Mathf.Max(dt, Time.unscaledDeltaTime)); // put somewhere else
            velocity = fresh ? Vector3.zero : Vector3.Lerp(velocity, (at - last) / dt, 1f - Mathf.Exp(-8f * dt));
            last = at;

            // Behind the way they are going, or facing if they aren't.
            Transform body = car != null ? car.transform : them.OnFoot != null ? them.OnFoot.transform : them.transform;
            Vector3 way = Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (way.magnitude < 2f) way = Vector3.ProjectOnPlane(body.forward, Vector3.up);
            if (way.sqrMagnitude < 0.01f) way = heading;
            if (way.sqrMagnitude < 0.01f) way = Vector3.forward;
            heading = fresh || heading == Vector3.zero ? way.normalized : Vector3.Slerp(heading, way.normalized, 1f - Mathf.Exp(-4f * dt)).normalized;

            Vector3 eye = at - heading * (car != null ? InCar : OnFoot) + Vector3.up * (car != null ? InCarHeight : OnFootHeight);
            eye.y = Mathf.Max(eye.y, GroundAt(eye) + Clearance); // on a slope the hill behind them is always in the way
            Vector3 back = eye - at;
            float wanted = back.magnitude, free = wanted;
            foreach (var hit in Physics.SphereCastAll(at, 0.25f, back / wanted, wanted, ~0, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody == null && hit.distance > 0f && !(hit.collider is TerrainCollider)) free = Mathf.Min(free, hit.distance);
            free = Mathf.Max(Nearest, free);
            distance = fresh ? free : Mathf.Min(wanted, ViewMath.Ease(distance, free, 3f, 15f, dt)); // in quickly and out slowly
            view.transform.position = at + back / wanted * distance;
            view.transform.rotation = Quaternion.LookRotation(at + Vector3.up * 0.3f - view.transform.position, Vector3.up);
            view.fieldOfView = GameSettings.ThirdPersonFov;
            fresh = false;
        }

        float GroundAt(Vector3 place)
        {
            var mountain = run.Mountain;
            if (mountain == null || mountain.Layout == null) return float.NegativeInfinity;
            MapPoint p = mountain.ToMap(place);
            return mountain.ToWorld(p, 0f).y;
        }

        void OnGUI()
        {
            if (watched != PlayerRoster.Nobody && prompt != null) MenuStyle.Prompt(prompt, 0.88f);
        }
    }
}
