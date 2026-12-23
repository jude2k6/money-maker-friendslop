using System.Collections.Generic;

namespace Downhill.Cars
{
    /// <summary>
    /// Which broken off parts to clear away. Never one that a player is near enough to go and pick up. Plain C#, so it is tested.
    /// </summary>
    public static class Leftovers
    {
        // Placeholders.
        public const int Most = 30;
        /// <summary>Metres. Anything nearer to a player than this stays, however many there are.</summary>
        public const float Near = 60f;
        /// <summary>Seconds since a player was last near.</summary>
        public const float Lasts = 120f, ModLasts = 600f;

        public struct Part
        {
            /// <summary>A mod is worth more, so it lasts longer and goes last.</summary>
            public bool mod;
            /// <summary>To the nearest player, metres.</summary>
            public float distance;
            /// <summary>Seconds since it broke off, or since anyone was near.</summary>
            public float alone;
        }

        public static bool IsNear(float distance) => distance <= Near;

        /// <summary>Fills in the places in the list of those to remove.</summary>
        public static void Find(IReadOnlyList<Part> parts, List<int> remove)
        {
            remove.Clear();
            var spare = new List<int>();
            for (int i = 0; i < parts.Count; i++)
            {
                if (IsNear(parts[i].distance)) continue;
                if (parts[i].alone > (parts[i].mod ? ModLasts : Lasts)) remove.Add(i);
                else spare.Add(i);
            }
            int over = parts.Count - remove.Count - Most;
            if (over <= 0) return;
            // Wheels and doors before mods, and whatever has been alone longest first.
            spare.Sort((a, b) => parts[a].mod != parts[b].mod ? parts[a].mod.CompareTo(parts[b].mod) : parts[b].alone.CompareTo(parts[a].alone));
            for (int i = 0; i < over && i < spare.Count; i++) remove.Add(spare[i]);
        }
    }
}
