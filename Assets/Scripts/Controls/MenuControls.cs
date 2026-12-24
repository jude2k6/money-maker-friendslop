#if ENABLE_INPUT_SYSTEM
using UnityEngine;
using UnityEngine.InputSystem;
#endif

namespace Downhill.Controls
{
    /// <summary>One frame of getting about a menu without a mouse.</summary>
    public struct MenuInput
    {
        /// <summary>Held directions, -1 to 1. Down is positive, as on the screen.</summary>
        public int x, y;
        public bool submitPressed, cancelPressed;
        /// <summary>The gamepad's Start, which opens the pause menu.</summary>
        public bool startPressed;
        /// <summary>Any of these controls is down.</summary>
        public bool held;
    }

    /// <summary>
    /// Fixed menu controls: arrows or WASD, Enter or Space, and Escape. On a gamepad the D-pad or left stick, A and B.
    /// Start on a gamepad opens the pause menu. They can't be rebound, or a bad binding could lock someone out of a menu.
    /// </summary>
    public static class MenuControls
    {
        public static MenuInput Read()
        {
            var m = new MenuInput();
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) m.x--;
                if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) m.x++;
                if (kb.upArrowKey.isPressed || kb.wKey.isPressed) m.y--;
                if (kb.downArrowKey.isPressed || kb.sKey.isPressed) m.y++;
                m.submitPressed = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
                m.cancelPressed = kb.escapeKey.wasPressedThisFrame;
                m.held = kb.enterKey.isPressed || kb.numpadEnterKey.isPressed || kb.spaceKey.isPressed || kb.escapeKey.isPressed;
            }
            var pad = DriverControls.CurrentGamepad;
            if (pad != null)
            {
                var stick = pad.leftStick.ReadValue();
                bool sideways = stick.x * stick.x > stick.y * stick.y;
                if (m.x == 0) m.x = pad.dpad.left.isPressed || sideways && stick.x < -0.5f ? -1 : pad.dpad.right.isPressed || sideways && stick.x > 0.5f ? 1 : 0;
                if (m.y == 0) m.y = pad.dpad.up.isPressed || !sideways && stick.y > 0.5f ? -1 : pad.dpad.down.isPressed || !sideways && stick.y < -0.5f ? 1 : 0;
                m.submitPressed |= pad.buttonSouth.wasPressedThisFrame;
                m.cancelPressed |= pad.buttonEast.wasPressedThisFrame;
                m.startPressed = StartPressed(pad);
                m.held |= pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.startButton.isPressed;
            }
            m.held |= m.x != 0 || m.y != 0;
#endif
            return m;
        }
#if ENABLE_INPUT_SYSTEM

        const float StartHold = 0.5f;
        static float startDown = -1f;
        static int startFired = -1; // every screen reads the controls, and all must get the same answer

        /// <summary>
        /// A press of Start. Controls saved before it was kept for the menu may use it for something, and then it has
        /// to be held instead, so that one press doesn't do both.
        /// </summary>
        static bool StartPressed(Gamepad pad)
        {
            var start = pad.startButton;
            if (!start.isPressed && !start.wasPressedThisFrame)
            {
                startDown = -1f;
                return false;
            }
            if (!StartIsBound()) return start.wasPressedThisFrame;
            if (start.wasPressedThisFrame) startDown = Time.unscaledTime;
            if (startDown >= 0f && Time.unscaledTime - startDown >= StartHold)
            {
                startDown = -1f;
                startFired = Time.frameCount;
            }
            return startFired == Time.frameCount;
        }

        static bool StartIsBound()
        {
            foreach (var action in ControlBindings.Driver.map.actions)
                foreach (var binding in action.bindings)
                    if (string.Equals(binding.effectivePath, "<Gamepad>/start", System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
#endif
    }
}
