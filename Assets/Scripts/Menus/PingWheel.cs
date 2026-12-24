using Downhill.Controls;
using Downhill.OnFoot;
using Downhill.Rules.Run;

namespace Downhill.Menus
{
    /// <summary>
    /// What the ping button does: a press marks what was pointed at, and holding it opens a choice of what to say about it.
    /// Letting go without choosing is the same as a press. Plain C#, so it is tested.
    /// </summary>
    public sealed class PingWheel : ChoiceWheel
    {
        enum Stage { Idle, Down, Choosing }

        /// <summary>Held for longer than this it is no press, seconds. A placeholder.</summary>
        public const float HoldSeconds = 0.25f;

        /// <summary>What can be chosen, clockwise from the top.</summary>
        public static readonly PingMeaning[] Choices = { PingMeaning.GoodLine, PingMeaning.Avoid, PingMeaning.Tow };

        Stage stage;
        float held;

        /// <summary>The button is down for a ping, whether or not there is anything to see yet.</summary>
        public bool Busy => stage != Stage.Idle;

        /// <summary>Call once a frame, after Point.</summary>
        /// <param name="number">The number key pressed, from 1, or 0.</param>
        /// <param name="blocked">A menu or another wheel has the controls. Whatever was going on is off.</param>
        /// <param name="aim">The button has just gone down: what is pointed at now is what the ping will be about.</param>
        /// <returns>The ping to place, or null.</returns>
        public PingMeaning? Tick(ButtonState button, int number, bool blocked, float dt, out bool aim)
        {
            aim = false;
            if (stage == Stage.Choosing && !IsOpen) stage = Stage.Idle; // Escape closed it
            if (blocked || button.cancelled) { Stop(); return null; }
            if (stage == Stage.Idle)
            {
                if (!button.pressed) return null;
                aim = true;
                stage = Stage.Down;
                held = 0f;
            }
            else held += dt;

            if (stage == Stage.Down)
            {
                if (button.released) return Done(-1);
                if (held < HoldSeconds) return null;
                stage = Stage.Choosing;
                Open();
                return null;
            }
            if (number > 0 && number <= Choices.Length) return Done(number - 1);
            return button.released ? Done(Pointed(Choices.Length)) : (PingMeaning?)null;
        }

        PingMeaning Done(int choice)
        {
            Stop();
            return choice < 0 ? PingMeaning.Look : Choices[choice];
        }

        /// <summary>Drops whatever was going on.</summary>
        public void Stop()
        {
            stage = Stage.Idle;
            Close();
        }
    }
}
