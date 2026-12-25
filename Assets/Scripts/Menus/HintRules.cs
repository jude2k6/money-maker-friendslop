using System;
using System.Collections.Generic;
using System.Text;

namespace Downhill.Menus
{
    /// <summary>
    /// Something a new player is told the first time it matters. They are saved by name. To add one: a value here, its place in HintRules.ByUrgency, its words in HintRules.Words, and in
    /// Hints.Look when it matters and when the player has done it.
    /// </summary>
    public enum Hint { Drive, Tow, PickUp, Load, Flip, Unstuck, Storm, Camp, Throw, Ping, Right, Hand, Ride }

    /// <summary>What the hints say. Plain C#, so it is tested. Which shows when is HintBoard's.</summary>
    public static class HintRules
    {
        /// <summary>Most urgent first.</summary>
        public static readonly Hint[] ByUrgency =
            { Hint.Flip, Hint.Unstuck, Hint.Storm, Hint.Ride, Hint.Load, Hint.PickUp, Hint.Right, Hint.Hand, Hint.Tow, Hint.Throw, Hint.Camp, Hint.Drive, Hint.Ping };

        /// <summary>These can't wait for the pause between hints, and push a lesser one aside.</summary>
        public static bool Urgent(Hint hint) => hint == Hint.Flip || hint == Hint.Unstuck || hint == Hint.Storm;

        public static int Bit(Hint hint) => 1 << (int)hint;

        /// <param name="key">What to press for an action, by its name in DriverProfile, or null if it has nothing on the device.</param>
        /// <param name="pad">That device is a gamepad.</param>
        /// <param name="holdSeconds">How long Flip is held to get unstuck.</param>
        /// <param name="routeStrip">The route strip is switched on, so it can be pointed to.</param>
        public static string Words(Hint hint, Func<string, string> key, bool pad, float holdSeconds, bool routeStrip)
        {
            bool missing = false;
            string Key(string action, string what)
            {
                string bound = key(action);
                if (!string.IsNullOrEmpty(bound)) return bound;
                missing = true;
                return $"(no {(pad ? "button" : "key")} set for {what})";
            }

            string words;
            switch (hint)
            {
                case Hint.Drive:
                    words = $"Drive with {Key("Throttle", "accelerating")}, brake and reverse with {Key("Brake", "braking")}, and steer with {Key("Steer", "steering")}.";
                    break;
                case Hint.Tow:
                    words = $"A hitch is in reach. {Key("Tow", "the tow rope")} ties your rope to it, and lets go again.";
                    break;
                case Hint.PickUp:
                    words = $"{Key("Use", "picking up")} picks this up. The heavier it is, the slower you go and the lower you jump.";
                    break;
                case Hint.Load:
                    words = $"Carry it to a car and press {Key("Use", "loading")} to load it. Pressed elsewhere, it puts it down.";
                    break;
                case Hint.Flip:
                    words = $"Tipped over? Once the car has stopped rolling, {Key("Flip", "flipping upright")} puts it back on its wheels.";
                    break;
                case Hint.Unstuck:
                    words = $"Stuck? Hold {Key("Flip", "getting unstuck")} for {holdSeconds:0.#} seconds to be put back on the trail.";
                    break;
                case Hint.Storm:
                    words = "A storm is following you down the mountain. Don't hang about." + (routeStrip ? " The bar on the left shows where it is." : "");
                    break;
                case Hint.Camp:
                    words = $"You've reached camp. {Key("Menu", "the camp screen")} opens the cargo board and repairs.";
                    break;
                case Hint.Throw:
                    words = $"Hold {Key("Throw", "throwing")} and let go to throw what you carry. A tap drops it. Light things go furthest.";
                    break;
                case Hint.Ping:
                    words = $"{Key("Ping", "pings")} shows the others what you are looking at. Hold it for more to say.";
                    break;
                case Hint.Right:
                    words = "This car is on its side. Two of you can push it back onto its wheels, by walking into its roof.";
                    break;
                case Hint.Hand:
                    words = $"Your teammate could use a hand. Hold {Key("Use", "giving a hand")} to help them up, on to their feet or over a steep edge.";
                    break;
                case Hint.Ride:
                    // On foot and on these the left stick is read directly, and wins over the triggers.
                    words = pad
                        ? "Lean left and right with the left stick to steer. Hold it back to brake."
                        : $"Lean left and right with {Key("Steer", "steering")} to steer. Hold {Key("Brake", "braking")} to lean back and brake.";
                    break;
                default: return "";
            }
            return missing ? words + " You can set it in Controls." : words;
        }

        const float Margin = 14f, Widest = 420f, Narrowest = 260f;
        /// <summary>The size of its letters, and what it goes down to where there is no room for that.</summary>
        public const int Letters = 19, SmallLetters = 16;

        /// <summary>
        /// Where the hint goes, in MenuStyle's units: at the top right, beside the run's lines at the top. On a narrow screen
        /// under them, and under PingControls' note at 0.3. If a full dashboard reaches up to there, it goes on the left
        /// instead, as in the middle it would cover the player's own car.
        /// </summary>
        /// <param name="linesWide">How wide the run's lines are, which are in the middle.</param>
        /// <param name="stripWide">What the route strip takes of the left side.</param>
        /// <param name="dashboard">Empty without one.</param>
        /// <param name="tallAt">How high the words are in a box this wide, with letters of this size.</param>
        /// <param name="left">It is on the left. Give it back for as long as the same hint is up: lines on the dashboard come and go, and it mustn't jump about while it is read.</param>
        public static Box Place(float screenWide, float screenTall, float linesWide, float stripWide, in Box dashboard, Func<float, int, float> tallAt, ref bool left, out int letters)
        {
            letters = Letters;
            float side = (screenWide - linesWide) / 2f - 2f * Margin, across = Math.Max(Narrowest, Math.Min(Widest, side));
            var right = new Box(screenWide - Margin - across, side < Narrowest ? screenTall * 0.37f : Margin, across, tallAt(across, letters));
            left = dashboard.tall > 0f && (left || right.Overlaps(dashboard));
            if (!left) return right;

            // Between the route strip and where MenuStyle.Prompt puts a wide prompt beside the dashboard.
            float prompt = screenWide, from = Math.Max(Margin, stripWide);
            across = Math.Min(Widest, DashLayout.Beside(screenWide, ref prompt, 0.35f * screenWide) - DashLayout.Gap - from);
            // And between the ping note, which reaches 36 below its middle, and the stunts at 0.62.
            float top = screenTall * 0.3f + 36f, bottom = screenTall * 0.62f - DashLayout.Gap, tall = tallAt(across, letters);
            if (tall > bottom - top) tall = tallAt(across, letters = SmallLetters);
            return new Box(from, Math.Max(top, Math.Min(screenTall * 0.37f, bottom - tall)), across, tall);
        }

        public static string Write(IEnumerable<Hint> seen) => string.Join(",", seen);

        /// <summary>Whatever isn't a hint this version knows is left out.</summary>
        public static HashSet<Hint> Read(string saved)
        {
            var seen = new HashSet<Hint>();
            foreach (string name in (saved ?? "").Split(','))
                foreach (Hint hint in ByUrgency)
                    if (hint.ToString() == name) seen.Add(hint);
            return seen;
        }
    }

    /// <summary>
    /// Which hint is up: one at a time, the most urgent first. It counts as seen once it has been up long enough to
    /// read, or as soon as the player has done the thing. Placeholder times.
    /// </summary>
    public sealed class HintBoard
    {
        /// <summary>Seconds on screen that count as read, and after which it goes.</summary>
        public const float ReadAfter = 4f, ShowsFor = 9f;
        /// <summary>The pause after one, and how long one stays once it no longer matters, so that it doesn't flicker.</summary>
        public const float Pause = 3f, Lingers = 1.5f;

        readonly HashSet<Hint> seen;
        float shown, gone, pause;

        public HintBoard(HashSet<Hint> seen = null) => this.seen = seen ?? new HashSet<Hint>();

        public IEnumerable<Hint> Seen => seen;
        public Hint? Showing { get; private set; }

        /// <param name="matters">A HintRules.Bit for each hint that fits what the player is doing now.</param>
        /// <param name="done">The same for each thing they have just done.</param>
        /// <param name="hidden">Nothing can be seen, so no time passes.</param>
        /// <returns>True if Seen has grown, and wants saving.</returns>
        public bool Tick(int matters, int done, float seconds, bool hidden)
        {
            bool grew = false;
            foreach (Hint hint in HintRules.ByUrgency)
            {
                if ((done & HintRules.Bit(hint)) == 0) continue;
                grew |= seen.Add(hint);
                if (Showing == hint) Take(Pause);
            }
            if (hidden) return grew;
            pause = Math.Max(0f, pause - seconds);

            Hint? next = null;
            foreach (Hint hint in HintRules.ByUrgency)
            {
                if ((matters & HintRules.Bit(hint)) == 0 || seen.Contains(hint)) continue;
                next = hint;
                break;
            }

            if (Showing is Hint up)
            {
                if (next is Hint other && other != up && HintRules.Urgent(other) && !HintRules.Urgent(up)) Put(other);
                else if ((matters & HintRules.Bit(up)) != 0)
                {
                    gone = 0f;
                    shown += seconds;
                    if (shown >= ReadAfter) grew |= seen.Add(up);
                    if (shown >= ShowsFor) Take(Pause);
                }
                else
                {
                    gone += seconds;
                    if (gone >= Lingers) Take(0f);
                }
            }
            else if (next is Hint first && (pause <= 0f || HintRules.Urgent(first))) Put(first);
            return grew;
        }

        /// <summary>Show them all again.</summary>
        public void Forget()
        {
            seen.Clear();
            Take(0f);
        }

        void Put(Hint hint)
        {
            Showing = hint;
            shown = gone = 0f;
        }

        void Take(float wait)
        {
            Showing = null;
            pause = wait;
        }
    }
}
