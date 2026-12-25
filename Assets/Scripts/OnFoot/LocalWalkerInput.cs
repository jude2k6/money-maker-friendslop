using System;
using Downhill.Animation;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Menus;
using Downhill.Settings;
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
        public float recentreSpeed = 100f;

        PlayerWalker walker;
        FollowCamera chase;
        Action<WalkInputState> send;
        Action<Emote> perform;
        Action<HandsAsk> ask;
        readonly ThrowCharge charge = new ThrowCharge();
        readonly EmoteWheel wheel = new EmoteWheel();
        Transform view;
        const float LevelPitch = 14f, PromptAt = 0.78f;
        float yaw, pitch = LevelPitch, lastLook = -10f;
        readonly SprintLatch sprint = new SprintLatch();
        bool lookingBack;
        float lastHeight;

        /// <summary>Faster down than any jump lands, m/s: they are falling.</summary>
        const float FallingSpeed = 8f;

        /// <summary>Where the camera looks. They walk and face as before while looking back.</summary>
        float ViewYaw => lookingBack ? yaw + 180f : yaw;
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
        /// <param name="ask">And for throwing, dropping and turning what they carry.</param>
        public void Begin(Action<WalkInputState> send, Action<Emote> perform = null, Action<HandsAsk> ask = null)
        {
            walker = GetComponent<PlayerWalker>();
            this.send = send;
            this.perform = perform ?? walker.RequestEmote;
            this.ask = ask ?? walker.Hands.Ask;
            chase = FollowCamera.Current;
            if (chase != null)
            {
                chase.enabled = false;
                view = chase.transform;
                lens = chase.GetComponent<Camera>();
                yaw = view.eulerAngles.y;
            }
            focus = walker.Focus;
            lastHeight = walker.transform.position.y;
        }

        void OnDestroy()
        {
            wheel.Close(); // or it would count as open for good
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
            FirstPerson.Adjust(ref s);
            lookingBack = DriverControls.LookBackHeld;
            if (lookingBack)
            {
                s.lookX = s.lookY = s.stickX = s.stickY = 0f;
                lastLook += Time.deltaTime; // or it would swing back meanwhile
            }

            float turn = s.lookX * mouseDegreesPerPixel + s.stickX * stickDegreesPerSecond * Time.deltaTime;
            float tip = s.lookY * mouseDegreesPerPixel + s.stickY * stickDegreesPerSecond * 0.6f * Time.deltaTime;
            if (turn != 0f || tip != 0f) lastLook = Time.time;
            var seat = InCar;
            var ride = seat == null && walker.Mount != null && walker.Mount.ByWeight ? walker.Mount : null;
            yaw += turn + TurnOfCar(seat) + TurnOfRide(ride);
            if (!inside) pitch = Mathf.Clamp(pitch - tip, -35f, 70f);
            else if (seat != null && !seat.OnRoof)
            {
                yaw = carYaw + ViewMath.SeatYaw(yaw - turn - carYaw, turn);
                pitch = ViewMath.SeatPitch(pitch - tip);
            }
            else pitch = ViewMath.FootPitch(pitch - tip);
            bool moving = s.right * s.right + s.forward * s.forward > 0.04f;
            // On a sled it stays behind them even while they do nothing, as left and right are the sled's.
            if ((moving || ride != null) && !lookingBack && !inside && !walker.Limp && seat == null && SettingsRules.Recentres(GameSettings.RecentreDelay, Time.time - lastLook))
                yaw = WalkMath.Recentre(yaw, walker.transform.eulerAngles.y, recentreSpeed, Time.deltaTime, fromAhead: ride != null);

            float height = walker.transform.position.y;
            bool falling = lastHeight - height > FallingSpeed * Time.deltaTime && Time.deltaTime > 0f;
            lastHeight = height;
            bool sprinting = sprint.Tick(GameSettings.SprintMode, s.sprint, s.sprintPressed, s.sprintByPad, moving,
                DriverControls.MenuOpen || walker.Limp || walker.Riding || falling, Time.deltaTime);

            var state = new WalkInputState { sprint = sprinting, jumpPressed = s.jumpPressed, usePressed = s.usePressed, useHeld = s.useHeld, menu = DriverControls.MenuOpen };
            Throwing();
            // They turn to face where they are going to throw.
            if ((inside || charge.Winding) && !walker.Riding) state.facing = WalkMath.PackFacing(yaw);
            // A passenger leans to the car's left and right, whichever way they look.
            state.byWeight = ride != null;
            WalkMath.Heading(ride != null ? 0f : seat != null ? carYaw : yaw, s.right, s.forward, out state.moveX, out state.moveZ);
            send(state);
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

        /// <summary>
        /// How far to turn the view with a sled, in either view and even while they look round or back, as left and right are the
        /// sled's. Eased, so that a trolley's shimmy doesn't shake it as much.
        /// </summary>
        float TurnOfRide(Ridable ride)
        {
            const float settles = 0.5f; // seconds
            const float mostFromBehind = 140f; // degrees a second. More than any but a spinning tray turns, which would whirl the view round
            bool same = ride != null && ride == wasRiding;
            wasRiding = ride;
            if (ride == null) return 0f;
            Vector3 ahead = Vector3.ProjectOnPlane(ride.transform.forward, Vector3.up);
            if (!same)
            {
                // It is about to be turned to face the way they did, a moment later still on a client. The view stays out of that.
                rideYaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(walker.Facing, Vector3.up)).eulerAngles.y;
                gotOnAt = Time.time;
                lastLook = -10f; // from behind it, the view comes round at once
            }
            if (Time.time - gotOnAt < settles || ahead.sqrMagnitude < 0.1f) return 0f; // nor while it stands on its nose
            return WalkMath.TurnWith(ref rideYaw, Quaternion.LookRotation(ahead).eulerAngles.y, inside ? 100000f : mostFromBehind, Time.deltaTime);
        }
        Ridable wasRiding;
        float rideYaw, gotOnAt;

        /// <summary>Hold the button and let go to throw, or tap it to drop. The host decides. This is for showing it, and for telling the host.</summary>
        void Throwing()
        {
            var hands = walker.Hands;
            var button = DriverControls.Throw;
            bool can = hands.CanThrow && !DriverControls.MenuOpen && !ChoiceWheel.AnyOpen; // a click may be meant for the wheel
            if (button.pressed && can)
            {
                charge.Begin(hands.Held);
                ask(new HandsAsk { what = HandsDo.WindUp });
            }
            if (!charge.Active) return;
            charge.Tick(Time.deltaTime, hands.Held, can && !button.cancelled && (button.held || button.released));
            if (!charge.Active) ask(new HandsAsk { what = HandsDo.Cancel });
            else if (button.released)
            {
                // From behind them, the camera usually looks a little down.
                float up = (inside ? 0f : LevelPitch) - pitch;
                ask(new HandsAsk { what = HandsDo.LetGo, held = ThrowMath.PackCharge(charge.Seconds), aim = ThrowMath.PackAim(up) });
                charge.Cancel();
            }
        }

        /// <summary>A small bar that fills up. The heavier the item the shorter it is, as it won't go as far.</summary>
        void DrawCharge(float scale)
        {
            float width = Mathf.Lerp(60f, 200f, ThrowMath.TopSpeed(walker.Hands.HeldKg) / ThrowMath.TopSpeed(25f)) * scale, height = 12f * scale, edge = Mathf.Max(1f, 2f * scale);
            var bar = new Rect((Screen.width - width) * 0.5f, Screen.height * PromptAt - height * 0.5f, width, height);
            float share = ThrowMath.Share(charge.Seconds);
            var was = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(bar.x - edge, bar.y - edge, bar.width + 2f * edge, bar.height + 2f * edge), Texture2D.whiteTexture);
            GUI.color = share < 1f ? Color.white : MenuStyle.Focus;
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * share, bar.height), Texture2D.whiteTexture);
            GUI.color = was;
        }

        /// <summary>The emote wheel. With full arms its button turns what they carry instead. While it is open the mouse and right stick point at it instead of looking round.</summary>
        void Emoting(ref OnFootControls s)
        {
            // A menu takes the controls away, which isn't letting go of the button.
            if (walker.Limp || DriverControls.MenuOpen) { wheel.Close(); return; }
            if (walker.Hands.Held != null)
            {
                wheel.Close();
                if (s.emotePressed && walker.Hands.CanThrow && !ChoiceWheel.AnyOpen) ask(new HandsAsk { what = HandsDo.Turn });
                return;
            }
            if (s.emotePressed && !ChoiceWheel.AnyOpen) wheel.Open();
            if (!wheel.IsOpen) return;
            wheel.Point(s.lookX, s.lookY, s.stickX, s.stickY);
            s.lookX = s.lookY = s.stickX = s.stickY = 0f;
            int number = DriverControls.NumberPressed(EmoteRules.Choosable.Length);
            if (number > 0) perform(wheel.Pick(EmoteRules.Choosable[number - 1]));
            else if (!s.emoteHeld) perform(wheel.Pick(wheel.Choice));
        }

        void DrawWheel()
        {
            var names = Array.ConvertAll(EmoteRules.Choosable, e => e.ToString());
            WheelView.Draw(names, Array.IndexOf(EmoteRules.Choosable, wheel.Choice), i => InCar != null && !EmoteRules.CanSit(EmoteRules.Choosable[i]));
        }

        /// <summary>Looks through their eyes, unless they are to be seen: tumbling, or showing off with an emote.</summary>
        bool LookFromInside(CarSeat seat)
        {
            bool on = wantInside && walker.model != null && !walker.Limp && walker.Emotes.Current == Emote.None;
            FirstPerson.Show(lens, on ? walker.model : null);
            if (on != inside || walker.Mount != wasOn)
            {
                if (on != inside) (pitch, focus) = (on ? 0f : LevelPitch, walker.Focus);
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
                seated.Place(view, seat.transform, seat.Saddle.position, raise + overLoad, Mathf.DeltaAngle(carYaw, ViewYaw), pitch);
                return true;
            }
            // Upright, however an animal or a sled tips.
            var mount = walker.Mount;
            Vector3 eyes = mount != null ? mount.Saddle.position + mount.Saddle.up * ViewMath.EyesAboveHips : walker.transform.position + Vector3.up * ViewMath.EyesAboveFeet;
            eyes += Quaternion.Euler(0f, ViewYaw, 0f) * Vector3.forward * ViewMath.EyesAhead;
            eyes.y = steady.Tick(eyes.y, 0.08f, Time.deltaTime) + overLoad;
            view.SetPositionAndRotation(eyes, Quaternion.Euler(pitch, ViewYaw, 0f));
            return true;
        }

        void LateUpdate()
        {
            if (view == null || SpectateCamera.Watching) return;
            var seat = InCar;
            if (LookFromInside(seat)) return;
            // At a car's speed, easing would leave the view far behind.
            // Nor when they have been put somewhere else.
            focus = seat != null || (walker.Focus - focus).sqrMagnitude > 100f ? walker.Focus : Vector3.Lerp(focus, walker.Focus, 1f - Mathf.Exp(-18f * Time.deltaTime));
            Quaternion facing = Quaternion.Euler(pitch, ViewYaw, 0f);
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

        /// <summary>Nothing for a control that they have left without a button.</summary>
        static string Also(string button, string what) => button == "" || button == "(none)" ? "" : $"   {button}: {what}";

        void OnGUI()
        {
            if (view != null && wheel.IsOpen) DrawWheel();
            if (view == null || SpectateCamera.Watching) return;
            if (charge.Winding) { DrawCharge(MenuStyle.PromptScale); return; }
            if (walker.Hands.NoRoom) { MenuStyle.Prompt("No room here", PromptAt); return; }
            string prompt = walker.Hands.Prompt(out bool isHint);
            if (prompt == null) return;
            if (!isHint) prompt = $"{DriverControls.UseHelp()}: {prompt}";
            if (walker.Hands.CanThrow) prompt += Also(DriverControls.ThrowHelp(), "drop, or hold to throw") + Also(DriverControls.EmoteHelp(), "turn it");
            MenuStyle.Prompt(prompt, PromptAt, clearOfDashboard: DriverHud.Taken.height > 0f);
        }
    }
}
