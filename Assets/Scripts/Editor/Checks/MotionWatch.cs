using System;
using System.Collections.Generic;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Follows one physics body for a while and says whether it went wrong: broken numbers, through the ground, or
    /// flung away by a joint. Plain C#, so it is tested.
    /// </summary>
    public sealed class MotionWatch
    {
        public readonly string name;
        /// <summary>Faster than this, m/s, and something threw it. Top speed is 30, or about 42 for a rocket.</summary>
        public double mostSpeed = 60;
        /// <summary>Spinning faster than this, radians a second. Unity stops at 50 here.</summary>
        public double mostSpin = 45;
        /// <summary>How far its middle can be below the ground, metres. Things roll about, and trees and ramps aren't ground.</summary>
        public double mostBuried = 0.4;

        public int Samples { get; private set; }
        public bool Broken { get; private set; }
        public double Speed { get; private set; }
        public double Spin { get; private set; }
        public double Buried { get; private set; } = double.NegativeInfinity;

        double[] low, high;

        public MotionWatch(string name) => this.name = name;

        /// <summary>One look at it: where it is, how fast it moves and spins, and the height of the ground there, or NaN if there is none to compare with.</summary>
        public void See(double x, double y, double z, double speed, double spin, double ground)
        {
            Samples++;
            double all = x + y + z + speed + spin;
            if (double.IsNaN(all) || double.IsInfinity(all)) { Broken = true; return; }
            Speed = Math.Max(Speed, speed);
            Spin = Math.Max(Spin, spin);
            if (!double.IsNaN(ground)) Buried = Math.Max(Buried, ground - y);
            var at = new[] { x, y, z };
            if (low == null) { low = (double[])at.Clone(); high = at; return; }
            for (int i = 0; i < 3; i++) { low[i] = Math.Min(low[i], at[i]); high[i] = Math.Max(high[i], at[i]); }
        }

        /// <summary>The longest side of the box it stayed inside, metres.</summary>
        public double Wander => low == null ? 0 : Math.Max(high[0] - low[0], Math.Max(high[1] - low[1], high[2] - low[2]));

        /// <summary>What went wrong, or null.</summary>
        public string Problem()
        {
            if (Broken) return $"{name} has a position or speed that isn't a number";
            if (Buried > mostBuried) return $"{name} went {Buried:0.0} m below the ground";
            if (Speed > mostSpeed) return $"{name} was thrown at {Speed:0} m/s";
            if (Spin > mostSpin) return $"{name} spun at {Spin:0} radians a second";
            return null;
        }

        /// <summary>Everything wrong with any of them.</summary>
        public static List<string> Problems(IEnumerable<MotionWatch> all)
        {
            var found = new List<string>();
            foreach (var w in all) if (w.Problem() is string p) found.Add(p);
            return found;
        }
    }

    /// <summary>Frame times, in seconds.</summary>
    public sealed class FrameTimes
    {
        readonly List<double> frames = new List<double>();

        public int Count => frames.Count;
        public void Add(double seconds) => frames.Add(seconds);

        public double Average
        {
            get
            {
                double sum = 0;
                foreach (double f in frames) sum += f;
                return frames.Count == 0 ? 0 : sum / frames.Count;
            }
        }

        /// <summary>19 frames in 20 are at least this quick.</summary>
        public double Slow
        {
            get
            {
                if (frames.Count == 0) return 0;
                var sorted = new List<double>(frames);
                sorted.Sort();
                return sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.95))];
            }
        }

        public string Describe() => frames.Count == 0 ? "no frames" :
            $"{Average * 1000:0.0} ms on average ({1 / Math.Max(1e-6, Average):0} a second), 1 in 20 slower than {Slow * 1000:0.0} ms, over {frames.Count} frames";
    }
}
