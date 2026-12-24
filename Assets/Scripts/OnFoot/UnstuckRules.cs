using System;
using Downhill.Rules.Mountain;

namespace Downhill.OnFoot
{
    /// <summary>The host's answer to someone who asks to be put back on the trail.</summary>
    public enum UnstuckAnswer : byte { Done, NotHere, TooSoon, Moving, NoRoom }

    /// <summary>
    /// Getting unstuck: holding the flip button puts a player, or the car they drive, back on the trail. They come out
    /// beside where they were or further up, never further down, so it is no way to get ahead. Plain C#, so it is tested.
    /// </summary>
    public static class UnstuckRules
    {
        // Placeholders, never playtested.
        /// <summary>How long the button is held, and how long until it works again, seconds.</summary>
        public const float HoldSeconds = 3f, Cooldown = 30f;
        /// <summary>Anyone faster than this isn't stuck, m/s.</summary>
        public const float MaxSpeed = 2f;
        /// <summary>Seconds in a ravine before the player is told about it.</summary>
        public const float HintAfter = 10f;
        /// <summary>If something is in the way, the next place to try is this much further up the trail, this many times.</summary>
        public const double StepBack = 4;
        public const int Places = 16;
        /// <summary>The logging truck must be further away than this. It needs about 15 m to stop.</summary>
        public const float TruckGap = 30f;
        /// <summary>Someone still on their way is never put nearer to the next camp than this, or it would arrive for them.</summary>
        public const double ShortOfCamp = 5;

        /// <summary>Whether the host does it, before looking for a place. Seconds since the last time it did.</summary>
        public static UnstuckAnswer Check(float speed, float sinceLast) =>
            sinceLast < Cooldown ? UnstuckAnswer.TooSoon : speed < MaxSpeed ? UnstuckAnswer.Done : UnstuckAnswer.Moving;

        /// <summary>This place is on the mountain, and not on the slope where players wait.</summary>
        public static bool IsOn(MountainLayout layout, MapPoint p) => p.X >= 0 && p.X <= layout.TotalWidth && p.Z >= 0 && p.Z <= layout.TotalLength;

        /// <summary>The nearest point on the trail that is no further down the mountain than they are, nor than the deepest they may go.</summary>
        public static bool FindStation(Trail trail, MapPoint from, double deepest, out double station)
        {
            station = 0;
            double limit = Math.Min(from.Z, deepest), best = double.PositiveInfinity;
            // From the bottom up. z only ever grows along the trail.
            for (int i = trail.Points.Length - 1; i >= 0; i--)
            {
                var p = trail.Points[i];
                if (!(p.Z <= limit)) continue;
                if (from.Z - p.Z > best) break; // the rest are all further away than that
                double d = from.DistanceTo(p);
                if (d >= best) continue;
                best = d;
                station = i * Trail.Step;
            }
            return !double.IsPositiveInfinity(best);
        }

        /// <summary>Down in a ravine, or on its walls.</summary>
        public static bool InRavine(MountainLayout layout, MapPoint p)
        {
            foreach (var r in layout.StageAt(p.Z).Ravines)
                if (p.DistanceTo(r.A, r.B, out _) < r.HalfWidth * 0.8) return true;
            return false;
        }

        /// <summary>The answer in words for the player.</summary>
        public static string Words(UnstuckAnswer answer, int secondsLeft)
        {
            switch (answer)
            {
                case UnstuckAnswer.Done: return "Back on the trail";
                case UnstuckAnswer.TooSoon: return $"You can get unstuck again in {secondsLeft} s";
                case UnstuckAnswer.Moving: return "Come to a stop first, then hold it again";
                case UnstuckAnswer.NoRoom: return "Something is in the way on the trail. Try again in a moment";
                default: return "You can't get unstuck here";
            }
        }
    }

    /// <summary>A button that does something once it has been held for long enough. Letting go starts it again.</summary>
    public struct HoldTimer
    {
        /// <summary>Seconds it has been held for.</summary>
        public float Held { get; private set; }
        bool done;

        /// <summary>Call once a frame. True once for each time it is held.</summary>
        public bool Tick(bool held, float seconds, float dt)
        {
            if (!held) { this = default; return false; }
            Held += dt;
            if (done || Held < seconds) return false;
            return done = true;
        }

        /// <summary>It is being held, and hasn't done anything yet.</summary>
        public bool Waiting => Held > 0f && !done;
    }
}
