using System;

namespace Downhill.Cars
{
    /// <summary>How much doors and the bonnet matter once they are loose. ALL PLACEHOLDERS, never playtested.</summary>
    public sealed class PanelConfig
    {
        /// <summary>Slower than this, m/s, the wind does nothing.</summary>
        public float windFrom = 8f;
        /// <summary>No harder than at this speed, m/s, or a rocket would be stopped by its own bonnet.</summary>
        public float windUpTo = 32f;
        /// <summary>Pull backwards on an open door, in newtons per (m/s)^2 over windFrom. It is out to one side, so the car drifts that way.</summary>
        public float doorDrag = 1.5f;
        /// <summary>The same for the bonnet, which stands up in the wind. It is in the middle, so it only slows the car.</summary>
        public float bonnetDrag = 1.6f;

        /// <summary>Where an open door is on the stock car: metres out from the middle, up, and forward.</summary>
        public float doorOut = 1.3f, doorUp = 0.85f, doorForward = 0.5f;
        /// <summary>Half of how far it sticks out, and how near a trunk must pass to catch it, metres.</summary>
        public float doorHalfWidth = 0.4f, doorReach = 0.7f;
        /// <summary>The weight behind a snag, kg, and the hardest it can be, m/s. Together the jerk on the car.</summary>
        public float snagKg = 90f, mostSnag = 5f;
        /// <summary>A snag this hard, m/s, takes the door off.</summary>
        public float tearsDoor = 11f;
    }

    /// <summary>
    /// What a loose door or bonnet does to the driving. An open door drags on its side and catches on trees, and an
    /// open bonnet slows the car at speed. Boots and bumpers are only for looks. Plain C#, so it is tested.
    /// </summary>
    public static class PanelEffects
    {
        public static readonly PanelConfig Config = new PanelConfig();

        /// <summary>The panels that are swinging about: loose, still on the car, and not held shut by a mod.</summary>
        public static CarPanels Swinging(CarPanels loose, CarPanels torn, CarPanels heldShut) => loose & ~torn & ~heldShut;

        /// <summary>The pull backwards at this forward speed, in newtons. None in reverse.</summary>
        public static float Drag(float forwardSpeed, float perSpeedSquared, PanelConfig c)
        {
            if (!(forwardSpeed > c.windFrom)) return 0f; // NaN too
            float speed = Math.Min(forwardSpeed, c.windUpTo);
            return perSpeedSquared * (speed * speed - c.windFrom * c.windFrom);
        }

        /// <summary>The jerk a snag gives the car, in N·s. bite is from CargoSnag.Bite.</summary>
        public static float Tug(float bite, PanelConfig c) => bite > 0f ? Math.Min(bite, c.mostSnag) * c.snagKg : 0f;
    }
}
