using System;
using System.Globalization;

namespace Downhill.Menus
{
    /// <summary>What a teammate is up to, as their tag shows it. The last three are trouble.</summary>
    public enum TagState { Driving, OnFoot, FarBehind, Flipped, NoCar }

    /// <summary>Placeholder numbers, in metres.</summary>
    public sealed class TagConfig
    {
        /// <summary>No tag closer than this, and at full strength from the second.</summary>
        public float hiddenWithin = 6f, fullBeyond = 20f;
        /// <summary>This far up the mountain from whoever is furthest down it.</summary>
        public float farBehind = 250f;
        /// <summary>A car whose up points less up than this is on its side or roof.</summary>
        public float flippedUp = 0.35f;
        /// <summary>How strong a tag is when nothing is wrong.</summary>
        public float calmAlpha = 0.8f;
        /// <summary>A player on foot is shown their own car from this far off.</summary>
        public float ownCarBeyond = 15f;
    }

    /// <summary>What a teammate's tag says and how strongly it shows. Free of Unity, so it can be tested.</summary>
    public static class TagRules
    {
        public static readonly TagConfig Config = new TagConfig();

        /// <param name="wrecked">Their own car is totalled. With a borrowed car that doesn't matter.</param>
        /// <param name="up">The y of their car's up, 1 when level. Not used on foot.</param>
        /// <param name="behind">Metres further up the mountain than the leader, or 0 where that means nothing.</param>
        public static TagState State(bool wrecked, bool onFoot, float up, float behind, TagConfig config)
        {
            if (wrecked && onFoot) return TagState.NoCar;
            if (!onFoot && up < config.flippedUp) return TagState.Flipped;
            if (behind > config.farBehind) return TagState.FarBehind;
            return onFoot ? TagState.OnFoot : TagState.Driving;
        }

        public static bool Trouble(TagState state) => state >= TagState.FarBehind;

        /// <summary>0 to 1: nothing when close, as they can be seen for themselves.</summary>
        public static float Alpha(float distance, TagState state, TagConfig config)
        {
            if (!(distance > config.hiddenWithin)) return 0f;
            float near = Math.Min(1f, (distance - config.hiddenWithin) / Math.Max(0.01f, config.fullBeyond - config.hiddenWithin));
            return Trouble(state) ? near : near * config.calmAlpha;
        }

        /// <summary>The tag of a player's own car while they are on foot, or null when they are next to it.</summary>
        public static string OwnCar(float distance, TagConfig config) => distance > config.ownCarBeyond ? "Your car  " + Distance(distance) : null;

        /// <summary>Rounded further out, or the number would never stop changing.</summary>
        public static string Distance(float metres)
        {
            if (metres >= 995f) return (metres / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " km";
            int m = (int)Math.Round(Math.Max(0f, metres));
            if (m >= 50) m = (int)Math.Round(metres / 5f) * 5;
            return m.ToString(CultureInfo.InvariantCulture) + " m";
        }

        /// <summary>Said in words as well as colour, so they can be told apart without it.</summary>
        public static string Note(TagState state)
        {
            switch (state)
            {
                case TagState.Driving: return null;
                case TagState.OnFoot: return "on foot";
                case TagState.FarBehind: return "FAR BEHIND";
                case TagState.Flipped: return "FLIPPED";
                case TagState.NoCar: return "NO CAR";
                default: throw new ArgumentOutOfRangeException(nameof(state));
            }
        }

        public static string Label(string name, float distance, TagState state)
        {
            string line = name + "  " + Distance(distance), note = Note(state);
            return note == null ? line : line + "\n" + note;
        }
    }
}
