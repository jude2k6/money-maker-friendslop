namespace Downhill.Rules.Economy
{
    /// <summary>
    /// How bad a knock is for cargo. Knocks are measured as the change in speed, m/s, like CarDamage. What the
    /// severity then does to an item depends on how fragile it is: see <see cref="CargoItem.ApplyImpact"/>.
    /// </summary>
    public static class CargoImpact
    {
        /// <summary>Knocks up to this are harmless. A drop from arm height is about 4 and does a little damage.</summary>
        public const float SafeLoose = 3f;
        /// <summary>The same for cargo stowed on a car, which starts to suffer when the car does.</summary>
        public const float SafeStowed = 4f;
        /// <summary>Counts as a severity of 1.</summary>
        public const float HardCrash = 14f;

        /// <summary>0 for a harmless knock, 1 for a hard crash, and more above that.</summary>
        public static float Severity(float changeInSpeed, bool stowed)
        {
            float safe = stowed ? SafeStowed : SafeLoose;
            // Written so that NaN is harmless too.
            return changeInSpeed > safe ? (changeInSpeed - safe) / (HardCrash - safe) : 0f;
        }
    }
}
