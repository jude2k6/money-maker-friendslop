using System;

namespace Downhill.World
{
    /// <summary>Sums for MountainWeather. Free of Unity, so they can be tested.</summary>
    public static class WeatherMath
    {
        /// <summary>Unity's exponential squared fog density that leaves 2% of a thing's own colour showing at this distance.</summary>
        public static float FogDensity(float sightMetres) => (float)Math.Sqrt(-Math.Log(0.02)) / sightMetres;
    }
}
