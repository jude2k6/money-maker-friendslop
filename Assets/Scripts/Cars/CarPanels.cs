using System;

namespace Downhill.Cars
{
    /// <summary>Panels that can be knocked loose. Synced as one byte.</summary>
    [Flags]
    public enum CarPanels : byte
    {
        None = 0, LeftDoor = 1, RightDoor = 2, Bonnet = 4, Boot = 8, FrontBumper = 16, RearBumper = 32,
        All = 63, Doors = LeftDoor | RightDoor,
    }

    public static class CarPanelHits
    {
        /// <summary>
        /// Which panels a hit springs open. x and z are where it landed on the car, in metres (right and forward),
        /// and severity runs from 0 to 1. Bumpers go first, then doors and lids.
        /// </summary>
        public static CarPanels Sprung(float x, float z, float severity)
        {
            var hit = CarPanels.None;
            if (severity >= 0.1f && z > 1.5f) hit |= CarPanels.FrontBumper;
            if (severity >= 0.1f && z < -1.5f) hit |= CarPanels.RearBumper;
            if (severity < 0.25f) return hit;
            if (z > 0.8f) hit |= CarPanels.Bonnet;
            else if (z < -1.2f) hit |= CarPanels.Boot;
            else if (Math.Abs(x) > 0.7f) hit |= x < 0f ? CarPanels.LeftDoor : CarPanels.RightDoor;
            // A really bad one flings everything open.
            if (severity >= 0.8f) hit |= CarPanels.LeftDoor | CarPanels.RightDoor | CarPanels.Bonnet | CarPanels.Boot;
            return hit;
        }

        /// <summary>
        /// Which doors a hit tears right off. Only one that was already hanging loose, and only if it is hit itself
        /// or the crash is a really bad one.
        /// </summary>
        public static CarPanels TornOff(float x, float z, float severity, CarPanels alreadyLoose)
        {
            var loose = alreadyLoose & CarPanels.Doors;
            if (severity >= 0.8f) return loose;
            if (severity < 0.3f || z > 0.8f || z < -1.2f || Math.Abs(x) <= 0.7f) return CarPanels.None;
            return loose & (x < 0f ? CarPanels.LeftDoor : CarPanels.RightDoor);
        }

        /// <summary>How much of the windshield a hit smashes, 0..1. y is up from the car's underside. Counts hits on the nose and the roof.</summary>
        public static float Windshield(float y, float z, float severity)
        {
            bool roof = y > 1.2f && z > -1.2f;
            if (!roof && z < 0.8f) return 0f;
            float past = severity - (roof ? 0.15f : 0.3f);
            return past > 0f ? Math.Min(past * 1.2f, 1f) : 0f;
        }
    }
}
