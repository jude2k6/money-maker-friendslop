using System;

namespace Downhill.Cars
{
    /// <summary>Paintable panels. Model materials are called Paint (the body) and Paint_Roof and so on. Saved by number, so only add to the end.</summary>
    public enum PaintPanel { Body, Bonnet, Roof, Boot, LeftDoor, RightDoor, LeftRear, RightRear }

    /// <summary>
    /// A colour choice for every panel, packed into one number (a byte per panel) so it is trivial to save and
    /// send. 0 means the panel's default colour, and anything else is a place in <see cref="Palette"/>, from 1.
    /// </summary>
    [Serializable]
    public struct PaintJob : IEquatable<PaintJob>
    {
        public const int PanelCount = 8;

        /// <summary>Name and 0xRRGGBB. Saved by position, so only add to the end.</summary>
        public static readonly (string name, int rgb)[] Palette =
        {
            ("Red", 0xBF261F), ("Orange", 0xEB6B14), ("Yellow", 0xEDBD1F), ("Lime", 0x9CCB3B),
            ("Green", 0x33993F), ("Teal", 0x1F9E96), ("Sky blue", 0x6DB7E3), ("Blue", 0x2659BF),
            ("Purple", 0x7A3FA8), ("Pink", 0xEB8C9E), ("Brown", 0x6E4527), ("Cream", 0xEDD49E),
            ("White", 0xE6E3D6), ("Primer grey", 0x858075), ("Black", 0x1C1C20), ("Rust", 0x6B381C),
        };

        public ulong packed;

        public PaintJob(ulong packed) => this.packed = packed;

        public int this[PaintPanel panel]
        {
            get => (int)(packed >> 8 * (int)panel & 0xFF);
            set
            {
                if (value < 0 || value > Palette.Length) throw new ArgumentOutOfRangeException(nameof(value));
                int shift = 8 * (int)panel;
                packed = packed & ~(0xFFUL << shift) | (ulong)value << shift;
            }
        }

        /// <summary>The same job with any colour that doesn't exist put back to the default. For saves and other players' choices.</summary>
        public PaintJob Checked()
        {
            var ok = this;
            for (int i = 0; i < PanelCount; i++)
                if (ok[(PaintPanel)i] > Palette.Length) ok[(PaintPanel)i] = 0;
            return ok;
        }

        /// <summary>Every panel a different colour from the ones before it, as if from eight different scrapped cars.</summary>
        public static PaintJob Random(Random random)
        {
            var colors = new int[Palette.Length];
            for (int i = 0; i < colors.Length; i++) colors[i] = i + 1;
            var job = new PaintJob();
            for (int i = 0; i < PanelCount; i++)
            {
                int pick = random.Next(i, colors.Length);
                (colors[i], colors[pick]) = (colors[pick], colors[i]);
                job[(PaintPanel)i] = colors[i];
            }
            return job;
        }

        /// <summary>Which panel a material paints. False if it isn't paint.</summary>
        public static bool TryPanel(string material, out PaintPanel panel)
        {
            panel = PaintPanel.Body;
            if (material == null || !material.StartsWith("Paint", StringComparison.Ordinal)) return false;
            string rest = material.Substring(5);
            for (int i = 1; i < PanelCount; i++)
                if (rest.StartsWith("_" + (PaintPanel)i, StringComparison.Ordinal)) panel = (PaintPanel)i;
            return true;
        }

        public bool Equals(PaintJob other) => packed == other.packed;
        public override bool Equals(object obj) => obj is PaintJob other && Equals(other);
        public override int GetHashCode() => packed.GetHashCode();
    }
}
