using Downhill.Controls;
using Downhill.OnFoot;
using Downhill.Rules.Run;

namespace Downhill.Menus
{
    /// <summary>What came of the ping button this frame. At most one of them is set.</summary>
    public struct PingPick
    {
        public PingMeaning? ping;
        public Phrase? phrase;
    }

    /// <summary>
    /// What the ping button does: a press marks what was pointed at, and holding it opens a choice of what to say about it.
    /// Letting go without choosing is the same as a press. The last choice opens the phrases of quick chat, which
    /// stay open without holding anything until one is pointed at and the button pressed again.
    /// Plain C#, so it is tested.
    /// </summary>
    public sealed class PingWheel : ChoiceWheel
    {
        enum Stage { Idle, Down, Choosing, Talking }

        // Placeholders.
        /// <summary>Held for longer than this it is no press, seconds.</summary>
        public const float HoldSeconds = 0.25f;
        /// <summary>The phrases close by themselves after this long, seconds, as they keep the player from looking round.</summary>
        public const float TalkSeconds = 8f;

        /// <summary>What can be chosen, clockwise from the top. After these comes quick chat.</summary>
        public static readonly PingMeaning[] Choices = { PingMeaning.GoodLine, PingMeaning.Avoid, PingMeaning.Tow };

        Stage stage;
        float held;

        /// <summary>The button is down for a ping, or something is open, whether or not there is anything to see yet.</summary>
        public bool Busy => stage != Stage.Idle;
        /// <summary>The phrases are open.</summary>
        public bool Talking => stage == Stage.Talking && IsOpen;
        /// <summary>How many there are to choose from now.</summary>
        public int Count => stage == Stage.Talking ? QuickChat.All.Length : Choices.Length + 1;

        /// <summary>Call once a frame, after Point.</summary>
        /// <param name="number">The number key pressed, from 1, or 0.</param>
        /// <param name="blocked">A menu or another wheel has the controls. Whatever was going on is off.</param>
        /// <param name="aim">The button has just gone down: what is pointed at now is what the ping will be about.</param>
        public PingPick Tick(ButtonState button, int number, bool blocked, float dt, out bool aim)
        {
            aim = false;
            if (stage >= Stage.Choosing && !IsOpen) stage = Stage.Idle; // Escape closed it
            if (blocked || button.cancelled) { Stop(); return default; }
            if (stage == Stage.Idle)
            {
                if (!button.pressed) return default;
                aim = true;
                stage = Stage.Down;
                held = 0f;
            }
            else held += dt;

            bool byKey = number > 0 && number <= Count;
            switch (stage)
            {
                case Stage.Down:
                    if (button.released) return Choose(-1);
                    if (held >= HoldSeconds) Turn(Stage.Choosing);
                    return default;
                case Stage.Choosing:
                    return byKey ? Choose(number - 1) : button.released ? Choose(Pointed(Count)) : default;
                default:
                    if (!byKey && !button.pressed)
                    {
                        if (held >= TalkSeconds) Stop();
                        return default;
                    }
                    int at = byKey ? number - 1 : Pointed(Count);
                    Stop();
                    return at < 0 ? default : new PingPick { phrase = QuickChat.All[at] }; // pointing at none of them is a way out
            }
        }

        PingPick Choose(int choice)
        {
            if (choice == Choices.Length)
            {
                Turn(Stage.Talking);
                return default;
            }
            Stop();
            return new PingPick { ping = choice < 0 ? PingMeaning.Look : Choices[choice] };
        }

        void Turn(Stage to)
        {
            stage = to;
            held = 0f;
            Open(); // pointing at nothing again
        }

        /// <summary>Drops whatever was going on.</summary>
        public void Stop()
        {
            stage = Stage.Idle;
            Close();
        }
    }
}
