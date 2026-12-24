using System.Linq;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Debugging;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Replay;
using Downhill.Rules.Run;
using Downhill.Settings;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// The ping button of this machine's player, on foot, driving or as a passenger. What it marks is in the middle of their
    /// view, in first and third person alike. Quick chat is behind the same button. While watching a teammate it does nothing, as behind any menu. NetworkRun
    /// adds this to itself.
    /// </summary>
    [DefaultExecutionOrder(-50)] // before the cameras look round
    public class PingControls : MonoBehaviour
    {
        const float NoteSeconds = 2f, NoteDown = 0.3f;
        /// <summary>Anything loose this close to them is their own load or limbs.</summary>
        const float OwnReach = 1.2f;

        public NetworkRun run;

        struct Aim { public bool hit; public PingOn on; public int target; public Vector3 at; }

        readonly PingWheel wheel = new PingWheel();
        static readonly string[] Names = System.Array.ConvertAll(PingWheel.Choices, PingRules.Words).Append("Quick chat").ToArray();
        static readonly string[] Phrases = System.Array.ConvertAll(QuickChat.All, QuickChat.Words);
        Aim aimed;
        string note;
        float notedAt, placedAt = -10f;

        void OnDisable() => wheel.Stop();

        /// <summary>Someone else has the controls.</summary>
        bool Blocked => run == null || !run.IsSpawned || DriverControls.MenuOpen || TuningPanel.IsOpen || RunPanel.IsOpen
            || CrashTheatre.OnScreen != null || ChoiceWheel.AnyOpen && !wheel.IsOpen;

        void Update()
        {
            var button = DriverControls.Ping;
            bool blocked = Blocked;
            if (!blocked && button.pressed && GameSettings.Callouts == CalloutMode.Off)
            {
                Note("Pings and quick chat are switched off in the settings");
                blocked = true;
            }
            int number = 0;
            if (wheel.IsOpen && !blocked)
            {
                var look = DriverControls.ReadLook(Cursor.lockState == CursorLockMode.Locked);
                wheel.Point(look.lookX, look.lookY, look.stickX, look.stickY);
                number = DriverControls.NumberPressed(wheel.Count);
            }
            var picked = wheel.Tick(button, number, blocked, Time.unscaledDeltaTime, out bool aim);
            if (wheel.IsOpen) FirstPerson.TakeLook();
            if (aim) aimed = TakeAim();
            if (picked.ping != null) Place(picked.ping.Value);
            if (picked.phrase != null) run.Say(picked.phrase.Value);
        }

        NetworkCar Me
        {
            get
            {
                var own = run.CarOf(run.LocalPlayer);
                return own != null && own.TryGetComponent(out NetworkCar me) ? me : null;
            }
        }

        /// <summary>What is in the middle of the view, past the player and whatever they are in, on or holding.</summary>
        Aim TakeAim()
        {
            var view = Camera.main;
            var me = Me;
            if (view == null || me == null) return default;
            Vector3 self = me.VoicePoint, way = view.transform.forward;
            // Not a tree between the player and the camera behind them.
            Vector3 from = view.transform.position + way * Mathf.Max(0f, Vector3.Dot(self - view.transform.position, way));
            var aboard = me.Aboard;
            var walker = me.OnFoot;
            var mount = walker != null && walker.Mount != null ? walker.Mount.Body : null;

            var found = new Aim();
            float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(from, way, PingRules.Reach, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= nearest) continue;
                var body = hit.rigidbody;
                if (body != null && (aboard != null && body == aboard.Body || walker != null && body == walker.Body || body == mount
                    || (hit.point - self).sqrMagnitude < OwnReach * OwnReach)) continue;
                nearest = hit.distance;
                found = new Aim { hit = true, at = hit.point };
                NetworkCar whose = null;
                if (body == null) continue;
                if (body.TryGetComponent(out CarController _)) (found.on, whose) = (PingOn.Car, body.GetComponent<NetworkCar>());
                else if (body.TryGetComponent(out PlayerWalker other) && other.Car != null) (found.on, whose) = (PingOn.Player, other.Car.GetComponent<NetworkCar>());
                found.target = whose != null && whose.IsSpawned && whose.NetworkObject.IsPlayerObject ? run.PlayerOfClient(whose.OwnerClientId) : PlayerRoster.Nobody;
                if (found.target == PlayerRoster.Nobody) found.on = PingOn.Place; // such as the wreck, which is nobody's
            }
            return found;
        }

        void Place(PingMeaning meaning)
        {
            var me = Me;
            if (me == null) return;
            var aim = aimed;
            // In a car, that is the one in need, unless they point at another.
            if (meaning == PingMeaning.Tow && aim.on != PingOn.Car && me.Aboard != null && me.Aboard.TryGetComponent(out NetworkCar ours))
            {
                int owner = run.PlayerOfClient(ours.OwnerClientId);
                if (owner != PlayerRoster.Nobody) aim = new Aim { hit = true, on = PingOn.Car, target = owner, at = ours.transform.position };
            }
            if (!aim.hit) { Note(PingRules.Words(PingAnswer.NothingThere)); return; }
            // It may have moved since, or gone.
            if (aim.on != PingOn.Place)
            {
                if (run.FindPinged(aim.on, aim.target, out Vector3 now)) aim.at = now;
                else aim.on = PingOn.Place;
            }
            var ping = new PingMark { player = run.LocalPlayer, meaning = meaning, on = aim.on, target = aim.target, x = aim.at.x, y = aim.at.y, z = aim.at.z };
            var answer = run.CheckPing(ping, me.VoicePoint);
            if (answer != PingAnswer.Ok) { Note(PingRules.Words(answer)); return; }
            if (Time.unscaledTime - placedAt < PingRules.Apart) return; // the host would only refuse it
            placedAt = Time.unscaledTime;
            run.PlacePing(ping);
        }

        void Note(string text)
        {
            note = text;
            notedAt = Time.unscaledTime;
        }

        void OnGUI()
        {
            if (wheel.IsOpen)
            {
                int chosen = wheel.Pointed(wheel.Count);
                if (wheel.Talking) WheelView.Draw(Phrases, chosen, centre: (chosen < 0 ? "Point at one, then press " : "Say it: ") + DriverControls.PingHelp());
                else WheelView.Draw(Names, chosen, centre: PingRules.Words(PingMeaning.Look), centreChosen: chosen < 0);
            }
            else if (note != null && Time.unscaledTime - notedAt < NoteSeconds && !DriverControls.MenuOpen) MenuStyle.Prompt(note, NoteDown);
        }
    }
}
