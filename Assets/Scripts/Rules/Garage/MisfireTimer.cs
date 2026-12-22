namespace Downhill.Rules.Garage
{
    /// <summary>
    /// Decides when the rocket booster misfires: after a random stretch of throttle the engine cuts out for a
    /// moment, then lights again with a bang. Every number is a placeholder.
    /// </summary>
    public sealed class MisfireTimer
    {
        public float minGap = 4f, maxGap = 12f;
        public float minCutOut = 0.3f, maxCutOut = 0.9f;

        readonly SeededRandom random;
        float untilNext, cutOutLeft;

        public MisfireTimer(SeededRandom random)
        {
            this.random = random;
            untilNext = random.Range(minGap, maxGap);
        }

        /// <summary>The engine is giving nothing right now.</summary>
        public bool CutOut => cutOutLeft > 0f;

        /// <summary>True on the step it lights again with a bang. Coasting is safe: only time on the throttle counts.</summary>
        public bool Step(float dt, bool throttle)
        {
            if (CutOut)
            {
                cutOutLeft -= dt;
                if (CutOut) return false;
                untilNext = random.Range(minGap, maxGap);
                return throttle;
            }
            if (!throttle) return false;
            untilNext -= dt;
            if (untilNext <= 0f) cutOutLeft = random.Range(minCutOut, maxCutOut);
            return false;
        }
    }
}
