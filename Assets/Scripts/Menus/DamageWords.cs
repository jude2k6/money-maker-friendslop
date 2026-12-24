using System;
using System.Collections.Generic;
using System.Globalization;
using Downhill.Cars;
using Downhill.Rules;

namespace Downhill.Menus
{
    /// <summary>
    /// What the dashboard says about the car: each kind of damage in plain words with what it does to the driving, where
    /// its weight is, and its speed. Free of Unity, so it can be tested. Limits are placeholders.
    /// </summary>
    public static class DamageWords
    {
        /// <summary>Damage smaller than this can't be felt, and isn't mentioned. From the second on it is called bad.</summary>
        public const float Least = 0.08f, Bad = 0.6f;
        /// <summary>Lines that fit on the dashboard.</summary>
        public const int MostLines = 6;
        /// <summary>How far the balance has to be from the empty car's before it is mentioned, as a share of the weight.</summary>
        public const float LeastAside = 0.04f, LeastAlong = 0.05f;

        static readonly string[] Wheels = { "Front left", "Front right", "Rear left", "Rear right" }; // as in CarDamageState

        /// <summary>The worst first.</summary>
        /// <param name="heldShut">Panels a mod holds shut, however loose.</param>
        public static List<string> Of(CarDamageState d, CarPanels heldShut)
        {
            d.EnsureArrays();
            var said = new List<(float weight, string text)>();
            for (int i = 0; i < CarDamageState.WheelCount; i++)
            {
                float loose = d.wheelLoose[i];
                if (d.wheelDetached[i]) said.Add((10f, Wheels[i] + " wheel gone"));
                else if (loose >= 1f) said.Add((3f, Wheels[i] + " wheel about to come off"));
                else if (loose >= Least) said.Add((loose, Wheels[i] + (loose >= Bad ? " wheel very loose" : " wheel loose")));
            }
            if (d.brakeFade >= Least) said.Add((2f * d.brakeFade, d.brakeFade >= Bad ? "Brakes nearly gone" : "Brakes weak"));
            float jam = Math.Abs(d.steeringJam), bend = Math.Abs(d.axleBend);
            string to = d.steeringJam < 0f ? "left" : "right";
            if (jam >= Least) said.Add((1.5f * jam, jam >= Bad ? $"Steering jammed: hardly turns {to}" : $"Steering stiff: turns {to} badly"));
            to = d.axleBend < 0f ? "left" : "right";
            if (bend >= Least) said.Add((1.5f * bend, bend >= Bad ? $"Axle badly bent: pulls hard {to}" : $"Axle bent: pulls {to}"));
            if (d.windshield >= Least) said.Add((d.windshield, d.windshield >= Bad ? "Windshield smashed: hard to see out" : "Windshield cracked"));

            var open = PanelEffects.Swinging(d.loosePanels, d.tornPanels, heldShut);
            var doors = open & CarPanels.Doors;
            if (doors == CarPanels.Doors) said.Add((0.3f, "Both doors open: they catch on trees"));
            else if (doors != CarPanels.None) said.Add((0.3f, (doors == CarPanels.LeftDoor ? "Left" : "Right") + " door open: catches on trees"));
            if ((open & CarPanels.Bonnet) != 0) said.Add((0.3f, "Bonnet open: slows the car"));
            var torn = d.tornPanels & CarPanels.Doors;
            if (torn == CarPanels.Doors) said.Add((0.05f, "Both doors gone"));
            else if (torn != CarPanels.None) said.Add((0.05f, (torn == CarPanels.LeftDoor ? "Left" : "Right") + " door gone"));

            var lines = new List<string>();
            // Sorted by hand, as List.Sort can swap two that weigh the same from one time to the next.
            while (said.Count > 0)
            {
                int worst = 0;
                for (int i = 1; i < said.Count; i++) if (said[i].weight > said[worst].weight) worst = i;
                if (lines.Count == MostLines - 1 && said.Count > 1) { lines.Add($"and {said.Count} more"); break; }
                lines.Add(said[worst].text);
                said.RemoveAt(worst);
            }
            return lines;
        }

        /// <summary>Which way everything on the car weighs it down the most, or null if it sits about as it does empty.</summary>
        /// <param name="emptyX">The empty car's balance point, as for LoadBalance. So is emptyZ.</param>
        public static string Load(LoadBalance now, float emptyX, float emptyZ, float halfTrack, float frontAxle, float rearAxle)
        {
            if (!(halfTrack > 0f) || !(frontAxle > rearAxle)) return null;
            var empty = new LoadBalance { x = emptyX, z = emptyZ };
            float right = now.RightShare(halfTrack) - empty.RightShare(halfTrack);
            float front = now.FrontShare(frontAxle, rearAxle) - empty.FrontShare(frontAxle, rearAxle);
            float aside = Math.Abs(right) / LeastAside, along = Math.Abs(front) / LeastAlong;
            if (!(Math.Max(aside, along) >= 1f)) return null;
            if (aside >= along) return right < 0f ? "Heavy on the left" : "Heavy on the right";
            return front < 0f ? "Heavy at the back" : "Heavy at the front";
        }

        public static string SpeedUnit(bool mph) => mph ? "mph" : "km/h";

        /// <summary>A speed in m/s as the number on the dial. Never negative.</summary>
        public static string Speed(float metresPerSecond, bool mph)
        {
            float shown = Math.Abs(metresPerSecond) * (mph ? 2.23694f : 3.6f);
            return float.IsNaN(shown) ? "0" : Math.Round(shown).ToString("0", CultureInfo.InvariantCulture);
        }
    }
}
