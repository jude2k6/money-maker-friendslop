using Downhill.Animation;
using Downhill.Controls;
using Downhill.Debugging;
using Downhill.Settings;
using UnityEngine;

namespace Downhill.CameraRig
{
    /// <summary>
    /// The view through the player's own eyes. FollowCamera uses it while they drive and LocalWalkerInput for
    /// everything else, so this holds what the two share: the switch, the lens, the hidden head, and the mouse.
    /// </summary>
    public static class FirstPerson
    {
        static PlayerAnimator headless;
        static bool lensOn;
        static float usualNear;
        static int toggled = -1;
        static bool mouseHeld;
        static int pointedFrame = -10;

        /// <summary>The player whose eyes this machine's camera looks through, driving, riding along or on foot, or null in every other view.</summary>
        public static PlayerAnimator Eyes => headless;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            headless = null;
            lensOn = mouseHeld = false;
            toggled = -1;
            pointedFrame = -10;
        }

        /// <summary>Call every frame that the mouse and stick point at something on the screen instead of looking round.</summary>
        public static void TakeLook() => pointedFrame = Time.frameCount;

        /// <summary>Reads the button, and says whether the player wants this view. Call from Update.</summary>
        public static bool Wanted()
        {
            // Both cameras may ask in the frame they change over.
            if (DriverControls.ViewPressed && toggled != Time.frameCount)
            {
                toggled = Time.frameCount;
                GameSettings.FirstPerson = !GameSettings.FirstPerson;
            }
            return GameSettings.FirstPerson;
        }

        /// <summary>Call every frame. Looks through this player's eyes, whose head is then only drawn as a shadow, or through nobody's with null.</summary>
        public static void Show(Camera camera, PlayerAnimator who)
        {
            if (who != headless)
            {
                if (headless != null) headless.HideHead(false);
                if (who != null) who.HideHead(true);
                headless = who;
            }
            if (camera == null) return;
            bool on = who != null;
            if (on && !lensOn) usualNear = camera.nearClipPlane;
            if (on) camera.nearClipPlane = ViewMath.NearClip;
            else if (lensOn) camera.nearClipPlane = usualNear;
            // Every frame, as either can be changed in the settings while they look.
            camera.fieldOfView = on ? GameSettings.FirstPersonField : GameSettings.ThirdPersonFov;
            lensOn = on;
        }

        /// <summary>
        /// Applies the player's speed and invert settings to how far the mouse and stick were moved. The one place
        /// that does, so call it once for each reading. For looking round only: the emote wheel points with the movement as it is.
        /// </summary>
        public static void Adjust(ref OnFootControls look)
        {
            if (Time.frameCount - pointedFrame <= 1) look.lookX = look.lookY = look.stickX = look.stickY = 0f;
            float mouse = GameSettings.MouseSensitivity, stick = GameSettings.StickSensitivity;
            look.lookX *= mouse;
            look.lookY *= GameSettings.InvertMouseY ? -mouse : mouse;
            look.stickX *= stick;
            look.stickY *= GameSettings.InvertStickY ? -stick : stick;
        }

        /// <summary>Holds the mouse for looking round, unless a menu or debug panel needs it. True while it does.</summary>
        public static bool HoldMouse()
        {
            mouseHeld = true;
            bool hold = !DriverControls.MenuOpen && !TuningPanel.IsOpen && !RunPanel.IsOpen && Application.isFocused;
            Cursor.lockState = hold ? CursorLockMode.Locked : CursorLockMode.None;
            return hold;
        }

        public static void ReleaseMouse()
        {
            if (!mouseHeld) return;
            mouseHeld = false;
            Cursor.lockState = CursorLockMode.None;
        }
    }

    /// <summary>The eyes of someone sitting in or on a car. They move and roll with it, less the shake of its suspension.</summary>
    public sealed class SeatedEyes
    {
        const float MostTilt = 4f, MostBounce = 0.04f, Quickness = 7f; // degrees, metres
        readonly SteadyHeight height = new SteadyHeight();
        Vector3 up;

        public void Reset()
        {
            height.Reset();
            up = Vector3.zero;
        }

        /// <param name="lift">Added to the height of the model's eyes over its hips, metres.</param>
        public void Place(Transform view, Transform car, Vector3 hips, float lift, float yaw, float pitch)
        {
            // The turn is the car's own, or the cabin would swim about. Only its nodding and rocking are eased.
            Vector3 real = car.up;
            up = up == Vector3.zero ? real : Vector3.Slerp(up, real, 1f - Mathf.Exp(-Quickness * Time.deltaTime));
            up = Vector3.RotateTowards(real, up, MostTilt * Mathf.Deg2Rad, 0f);
            Vector3 eyes = hips + car.up * (ViewMath.EyesAboveHips + lift) + car.forward * ViewMath.EyesAhead;
            eyes.y = height.Tick(eyes.y, MostBounce, Time.deltaTime);
            view.SetPositionAndRotation(eyes, Quaternion.FromToRotation(real, up) * car.rotation * Quaternion.Euler(pitch, yaw, 0f));
        }
    }
}
