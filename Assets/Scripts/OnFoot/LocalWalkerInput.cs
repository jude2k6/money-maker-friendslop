using System;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Debugging;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// The player on this machine, on foot: reads their controls, and borrows their car's camera to look round
    /// with. Added when they get out. The camera goes back to the car when they get in and this is destroyed.
    /// </summary>
    [DefaultExecutionOrder(200)] // after everything has moved
    [RequireComponent(typeof(PlayerWalker))]
    public class LocalWalkerInput : MonoBehaviour
    {
        public float distance = 4.2f;
        public float mouseDegreesPerPixel = 0.12f, stickDegreesPerSecond = 170f;
        [Tooltip("Seconds without looking round before the camera swings back behind the player.")]
        public float recentreDelay = 3f;
        public float recentreSpeed = 100f;

        PlayerWalker walker;
        CarController car;
        FollowCamera chase;
        LocalCarInput.Scheme keys;
        int gamepadSlot;
        Action<WalkInputState> send;
        Transform view;
        float yaw, pitch = 14f, lastLook = -10f;
        Vector3 focus;
        bool mouse, mouseFreed;

        /// <param name="send">Where the input goes: straight to the walker, or to the host.</param>
        public void Begin(CarController from, LocalCarInput.Scheme scheme, int slot, Action<WalkInputState> send)
        {
            walker = GetComponent<PlayerWalker>();
            car = from;
            keys = scheme;
            gamepadSlot = slot;
            this.send = send;
            mouse = scheme != LocalCarInput.Scheme.Arrows; // split-screen's Player 1 has the mouse
            chase = FollowCamera.Following(from.Body);
            if (chase != null)
            {
                chase.enabled = false;
                view = chase.transform;
                yaw = view.eulerAngles.y;
            }
            focus = walker.Focus;
        }

        void OnDestroy()
        {
            if (mouse) Cursor.lockState = CursorLockMode.None;
            if (chase == null) return;
            chase.enabled = true;
            chase.SnapToTarget();
        }

        void Update()
        {
            if (send == null) return;
            bool looking = UpdateMouse();
            var s = DriverControls.ReadOnFoot(keys, gamepadSlot, looking);

            float turn = s.lookX * mouseDegreesPerPixel + s.stickX * stickDegreesPerSecond * Time.deltaTime;
            float tip = s.lookY * mouseDegreesPerPixel + s.stickY * stickDegreesPerSecond * 0.6f * Time.deltaTime;
            if (turn != 0f || tip != 0f) lastLook = Time.time;
            yaw += turn;
            pitch = Mathf.Clamp(pitch - tip, -35f, 70f);
            bool moving = s.right * s.right + s.forward * s.forward > 0.04f;
            if (moving && !walker.Limp && Time.time - lastLook > recentreDelay)
                yaw = WalkMath.Recentre(yaw, walker.transform.eulerAngles.y, recentreSpeed, Time.deltaTime);

            var state = new WalkInputState { jumpPressed = s.jumpPressed, usePressed = s.usePressed };
            WalkMath.Heading(yaw, s.right, s.forward, out state.moveX, out state.moveZ);
            send(state);
        }

        /// <summary>Holds the mouse for looking round, unless a menu needs it or Escape has let it go.</summary>
        bool UpdateMouse()
        {
            if (!mouse) return false;
            if (DriverControls.EscapePressed && !ControlsOpen) mouseFreed = !mouseFreed;
            bool hold = !mouseFreed && !ControlsOpen && !TuningPanel.IsOpen && Application.isFocused;
            Cursor.lockState = hold ? CursorLockMode.Locked : CursorLockMode.None;
            return hold;
        }

#if ENABLE_INPUT_SYSTEM
        static bool ControlsOpen => ControlsScreen.IsOpen;
#else
        static bool ControlsOpen => false;
#endif

        void LateUpdate()
        {
            if (view == null) return;
            focus = Vector3.Lerp(focus, walker.Focus, 1f - Mathf.Exp(-18f * Time.deltaTime));
            Quaternion facing = Quaternion.Euler(pitch, yaw, 0f);
            float room = distance;
            // Don't go inside the scenery. While limp the loose limbs would get in the way.
            if (!walker.Limp && Physics.SphereCast(walker.Focus, 0.2f, facing * Vector3.back, out var hit, distance, ~0, QueryTriggerInteraction.Ignore))
                room = Mathf.Max(0.6f, hit.distance);
            view.SetPositionAndRotation(focus + facing * Vector3.back * room, facing);
        }

        void OnGUI()
        {
            if (view == null || car == null || walker.Limp || !car.TryGetComponent(out CarBoarding boarding) || !boarding.CanReach(walker)) return;
            Rect area = view.GetComponent<Camera>().pixelRect;
            var style = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            // Screen space counts up from the bottom, and the GUI down from the top.
            GUI.Box(new Rect(area.center.x - 110f, Screen.height - area.yMin - area.height * 0.25f, 220f, 30f), $"{DriverControls.UseHelp(keys)}: get in", style);
        }
    }
}
