using System;
using Downhill.Animation;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Controls;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// The player on this machine, on foot: reads their controls, and borrows the car's camera to look round
    /// with, from behind them or through their eyes. Added when they get out. The camera goes back to a car when
    /// they get in and this is destroyed.
    /// </summary>
    [DefaultExecutionOrder(200)] // after everything has moved
    [RequireComponent(typeof(PlayerWalker))]
    public class LocalWalkerInput : MonoBehaviour
    {
        public float distance = 4.2f;
        [Tooltip("The same for a passenger, who is looking at a whole car.")]
        public float distanceInCar = 6.5f;
        public float mouseDegreesPerPixel = 0.12f, stickDegreesPerSecond = 170f;
        [Tooltip("Seconds without looking round before the camera swings back behind the player.")]
        public float recentreDelay = 3f;
        public float recentreSpeed = 100f;

        PlayerWalker walker;
        FollowCamera chase;
        Action<WalkInputState> send;
        Action<Emote> perform;
        readonly EmoteWheel wheel = new EmoteWheel();
        Transform view;
        float yaw, pitch = 14f, lastLook = -10f;
        Vector3 focus;
        Camera lens;
        readonly SeatedEyes seated = new SeatedEyes();
        readonly SteadyHeight steady = new SteadyHeight();
        Ridable wasOn;
        bool wantInside, inside;
        float overLoad;
        float carYaw;
        CarSeat wasIn;
        static readonly RaycastHit[] behind = new RaycastHit[16];

        /// <param name="send">Where the input goes: straight to the walker, or to the host.</param>
        /// <param name="perform">The same for an emote. Null for straight to the walker.</param>
        public void Begin(Action<WalkInputState> send, Action<Emote> perform = null)
        {
            walker = GetComponent<PlayerWalker>();
            this.send = send;
            this.perform = perform ?? walker.RequestEmote;
            chase = FollowCamera.Current;
            if (chase != null)
            {
                chase.enabled = false;
                view = chase.transform;
                lens = chase.GetComponent<Camera>();
                yaw = view.eulerAngles.y;
            }
            focus = walker.Focus;
        }

        void OnDestroy()
        {
            FirstPerson.ReleaseMouse();
            FirstPerson.Show(lens, null);
            if (chase == null) return;
            chase.enabled = true;
            chase.SnapToTarget();
        }

        void Update()
        {
            if (send == null) return;
            bool looking = FirstPerson.HoldMouse();
            wantInside = FirstPerson.Wanted();
            var s = DriverControls.ReadOnFoot(looking);
            Emoting(ref s);

            LookTurn(s, out float turn, out float tip);
            if (turn != 0f || tip != 0f) lastLook = Time.time;
            var seat = InCar;
            yaw += turn + TurnOfCar(seat);
            if (!inside) pitch = Mathf.Clamp(pitch - tip, -35f, 70f);
            else if (seat != null && !seat.OnRoof)
            {
                yaw = carYaw + ViewMath.SeatYaw(yaw - turn - carYaw, turn);
                pitch = ViewMath.SeatPitch(pitch - tip);
            }
            else pitch = ViewMath.FootPitch(pitch - tip);
            bool moving = s.right * s.right + s.forward * s.forward > 0.04f;
            if (moving && !inside && !walker.Limp && seat == null && Time.time - lastLook > recentreDelay)
                yaw = WalkMath.Recentre(yaw, walker.transform.eulerAngles.y, recentreSpeed, Time.deltaTime);

            var state = new WalkInputState { sprint = s.sprint, jumpPressed = s.jumpPressed, usePressed = s.usePressed };
            if (inside && !walker.Riding) state.facing = WalkMath.PackFacing(yaw);
            // A passenger leans to the car's left and right, whichever way they look.
            WalkMath.Heading(seat != null ? carYaw : yaw, s.right, s.forward, out state.moveX, out state.moveZ);
            send(state);
        }

        /// <summary>How far this frame's looking round turns the view, in degrees. The one place for sensitivity and inverting to go.</summary>
        void LookTurn(in OnFootControls s, out float turn, out float tip)
        {
            turn = s.lookX * mouseDegreesPerPixel + s.stickX * stickDegreesPerSecond * Time.deltaTime;
            tip = s.lookY * mouseDegreesPerPixel + s.stickY * stickDegreesPerSecond * 0.6f * Time.deltaTime;
        }

        /// <summary>Their place on a car, if they are a passenger.</summary>
        CarSeat InCar => walker.Mount is CarSeat seat && seat != null ? seat : null;

        /// <summary>How far the car they are in has turned since the last frame, so that the view turns with it.</summary>
        float TurnOfCar(CarSeat seat)
        {
            float last = carYaw;
            bool same = seat != null && seat == wasIn;
            wasIn = seat;
            if (seat == null) return 0f;
            Vector3 ahead = Vector3.ProjectOnPlane(seat.transform.forward, Vector3.up);
            if (ahead.sqrMagnitude > 0.1f) carYaw = Quaternion.LookRotation(ahead).eulerAngles.y; // not while it stands on its nose
            return same ? Mathf.DeltaAngle(last, carYaw) : 0f;
        }

        /// <summary>The emote wheel. While it is open the mouse and right stick point at it instead of looking round.</summary>
        void Emoting(ref OnFootControls s)
        {
            // A menu takes the controls away, which isn't letting go of the button.
            if (walker.Limp || DriverControls.MenuOpen) { wheel.Close(); return; }
            if (s.emotePressed) wheel.Open();
            if (!wheel.IsOpen) return;
            wheel.Point(s.lookX, s.lookY, s.stickX, s.stickY);
            s.lookX = s.lookY = s.stickX = s.stickY = 0f;
            int number = DriverControls.NumberPressed(EmoteRules.Choosable.Length);
            if (number > 0) perform(wheel.Pick(EmoteRules.Choosable[number - 1]));
            else if (!s.emoteHeld) perform(wheel.Pick(wheel.Choice));
        }

        void DrawWheel(float scale)
        {
            var style = new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(22f * scale), alignment = TextAnchor.MiddleCenter };
            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var size = new Vector2(170f, 44f) * scale;
            var choice = wheel.Choice;
            for (int i = 0; i < EmoteRules.Choosable.Length; i++)
            {
                float a = i * 2f * Mathf.PI / EmoteRules.Choosable.Length;
                var at = middle + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * (190f * scale);
                var emote = EmoteRules.Choosable[i];
                style.normal.textColor = InCar != null && !EmoteRules.CanSit(emote) ? Color.gray : emote == choice ? Color.yellow : Color.white;
                GUI.Box(new Rect(at - size * 0.5f, size), emote == choice ? $"> {i + 1}  {emote} <" : $"{i + 1}  {emote}", style);
            }
        }

        /// <summary>Looks through their eyes, unless they are to be seen: tumbling, or showing off with an emote.</summary>
        bool LookFromInside(CarSeat seat)
        {
            bool on = wantInside && walker.model != null && !walker.Limp && walker.Emotes.Current == Emote.None;
            FirstPerson.Show(lens, on ? walker.model : null);
            if (on != inside || walker.Mount != wasOn)
            {
                if (on != inside) (pitch, focus) = (on ? 0f : 14f, walker.Focus);
                seated.Reset();
                steady.Reset();
                overLoad = 0f;
                if (on && seat != null) (yaw, pitch) = (carYaw, 0f);
            }
            inside = on;
            wasOn = walker.Mount;
            if (!on) return false;

            // Whatever they carry is held up in front of their face.
            var held = walker.Hands.Held;
            float lift = held != null ? ViewMath.OverLoad(walker.Hands.HoldPoint(held).y + held.Box.size.y) : 0f;
            overLoad = Mathf.Lerp(overLoad, lift, 1f - Mathf.Exp(-8f * Time.deltaTime));
            if (seat != null)
            {
                float raise = seat.OnRoof ? 0f : CarBody.ShapeOf(seat).eyeLift;
                seated.Place(view, seat.transform, seat.Saddle.position, raise + overLoad, Mathf.DeltaAngle(carYaw, yaw), pitch);
                return true;
            }
            // Upright, however an animal or a sled tips.
            var mount = walker.Mount;
            Vector3 eyes = mount != null ? mount.Saddle.position + mount.Saddle.up * ViewMath.EyesAboveHips : walker.transform.position + Vector3.up * ViewMath.EyesAboveFeet;
            eyes += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * ViewMath.EyesAhead;
            eyes.y = steady.Tick(eyes.y, 0.08f, Time.deltaTime) + overLoad;
            view.SetPositionAndRotation(eyes, Quaternion.Euler(pitch, yaw, 0f));
            return true;
        }

        void LateUpdate()
        {
            if (view == null) return;
            var seat = InCar;
            if (LookFromInside(seat)) return;
            // At a car's speed, easing would leave the view far behind.
            // Nor when they have been put somewhere else.
            focus = seat != null || (walker.Focus - focus).sqrMagnitude > 100f ? walker.Focus : Vector3.Lerp(focus, walker.Focus, 1f - Mathf.Exp(-18f * Time.deltaTime));
            Quaternion facing = Quaternion.Euler(pitch, yaw, 0f);
            float room = distance;
            // Don't go inside the scenery. While limp the loose limbs would get in the way.
            if (seat != null) room = RoomBehind(seat, facing);
            else if (!walker.Limp && Physics.SphereCast(walker.Focus, 0.2f, facing * Vector3.back, out var hit, distance, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore))
                room = Mathf.Max(0.6f, hit.distance);
            view.SetPositionAndRotation(focus + facing * Vector3.back * room, facing);
        }

        /// <summary>How far back the camera can go before it meets something other than the car.</summary>
        float RoomBehind(CarSeat seat, Quaternion facing)
        {
            float room = distanceInCar;
            int count = Physics.SphereCastNonAlloc(walker.Focus, 0.2f, facing * Vector3.back, behind, distanceInCar, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (behind[i].rigidbody != seat.Body) room = Mathf.Min(room, Mathf.Max(0.6f, behind[i].distance));
            return room;
        }

        void OnGUI()
        {
            if (view != null && wheel.IsOpen) DrawWheel(Mathf.Max(0.75f, Screen.height / 1080f));
            bool isHint = false;
            string prompt = view != null ? walker.Hands.Prompt(out isHint) : null;
            if (prompt == null) return;
            // Sized for a 1080p screen and scaled up from there, but never too small to read.
            float scale = Mathf.Max(0.75f, Screen.height / 1080f);
            int side = Mathf.RoundToInt(22f * scale), top = Mathf.RoundToInt(12f * scale);
            var style = new GUIStyle(GUI.skin.box)
            {
                fontSize = Mathf.RoundToInt(24f * scale), alignment = TextAnchor.MiddleCenter, wordWrap = false,
                padding = new RectOffset(side, side, top, top),
            };
            style.normal.textColor = Color.white;
            var text = new GUIContent(isHint ? prompt : $"{DriverControls.UseHelp()}: {prompt}");
            Vector2 size = style.CalcSize(text);
            float most = Screen.width * 0.9f; // a narrow window gets two lines instead of a cut-off one
            if (size.x > most)
            {
                style.wordWrap = true;
                size = new Vector2(most, style.CalcHeight(text, most));
            }
            GUI.Box(new Rect((Screen.width - size.x) * 0.5f, Screen.height * 0.78f - size.y * 0.5f, size.x, size.y), text, style);
        }
    }
}
