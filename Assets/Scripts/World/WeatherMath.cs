using System;

namespace Downhill.World
{
    /// <summary>Sums for MountainWeather. Free of Unity, so they can be tested.</summary>
    public static class WeatherMath
    {
        /// <summary>Unity's exponential squared fog density that leaves 2% of a thing's own colour showing at this distance.</summary>
        public static float FogDensity(float sightMetres) => (float)Math.Sqrt(-Math.Log(0.02)) / sightMetres;

        /// <summary>Two fogs in the same place. What shows through both is what each lets through, multiplied.</summary>
        public static float Together(float density, float other) => (float)Math.Sqrt(density * (double)density + other * (double)other);

        /// <summary>
        /// The fog density with some of the storm (0 to 1) added. The storm alone never takes sight below its least,
        /// but fog that was already thicker than that stays as it was.
        /// </summary>
        public static float WithStorm(float density, float storm, StormConfig config) =>
            storm <= 0f ? density : Math.Max(density, Math.Min(Together(density, storm * FogDensity(config.sight)), FogDensity(config.leastSight)));
    }
}
