#if ENABLE_INPUT_SYSTEM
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
        /// <summary>Any of these controls is down.</summary>
        public bool held;
    }

    /// <summary>
    /// Fixed menu controls: arrows or WASD, Enter or Space, and Escape. On a gamepad the D-pad or left stick, A and B.
    /// They can't be rebound, or a bad binding could lock someone out of a menu.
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
                m.held |= pad.buttonSouth.isPressed || pad.buttonEast.isPressed;
            }
            m.held |= m.x != 0 || m.y != 0;
#endif
            return m;
        }
    }
}
