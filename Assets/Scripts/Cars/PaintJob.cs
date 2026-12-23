using System;

namespace Downhill.Cars
{
    /// <summary>Paintable panels. Model materials are called Paint (the body) and Paint_Roof and so on. Saved by number, so only add to the end.</summary>
    public enum PaintPanel { Body, Bonnet, Roof, Boot, LeftDoor, RightDoor, LeftRear, RightRear }

    /// <summary>What the paint is like, over whatever colour it is. Saved by number, so only add to the end, up to 8.</summary>
    public enum PaintFinish { Factory, Polished, Matte, Metallic, Chrome, Rusty }

    /// <summary>
    /// A colour and a finish for every panel, packed into one number (a byte per panel) so it is trivial to save and
    /// send. The low 5 bits are the colour: 0 means the panel's default, and anything else is a place in
    /// <see cref="Palette"/>, from 1. The top 3 bits are the <see cref="PaintFinish"/>, so jobs saved before there
    /// were finishes read as they did.
    /// </summary>
    [Serializable]
    public struct PaintJob : IEquatable<PaintJob>
    {
        public const int PanelCount = 8;
        public const int FinishCount = 6;
        const int ColorBits = 5, ColorMask = (1 << ColorBits) - 1;

        /// <summary>How metallic and how smooth each finish is, in PaintFinish order. Factory is left as the model has it.</summary>
        public static readonly (string name, float metallic, float smoothness)[] Finishes =
        {
            ("Factory", 0f, 0f), ("Polished", 0f, 0.75f), ("Matte", 0f, 0f),
            ("Metallic", 0.65f, 0.6f), ("Chrome", 1f, 0.92f), ("Rusty", 0f, 0.12f),
        };

        /// <summary>Name and 0xRRGGBB. Saved by position, so only add to the end, up to 31.</summary>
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
            get => (int)(packed >> 8 * (int)panel) & ColorMask;
            set
            {
                if (value < 0 || value > Palette.Length) throw new ArgumentOutOfRangeException(nameof(value));
                int shift = 8 * (int)panel;
                packed = packed & ~((ulong)ColorMask << shift) | (ulong)value << shift;
            }
        }

        public PaintFinish Finish(PaintPanel panel) => (PaintFinish)((int)(packed >> 8 * (int)panel + ColorBits) & 7);

        public void SetFinish(PaintPanel panel, PaintFinish finish)
        {
            if ((int)finish < 0 || (int)finish >= FinishCount) throw new ArgumentOutOfRangeException(nameof(finish));
            int shift = 8 * (int)panel + ColorBits;
            packed = packed & ~(7UL << shift) | (ulong)finish << shift;
        }

        /// <summary>The same job with any colour or finish that doesn't exist put back to the default. For saves and other players' choices.</summary>
        public PaintJob Checked()
        {
            var ok = this;
            for (int i = 0; i < PanelCount; i++)
            {
                var panel = (PaintPanel)i;
                if (ok[panel] > Palette.Length) ok.packed &= ~((ulong)ColorMask << 8 * i);
                if ((int)ok.Finish(panel) >= FinishCount) ok.SetFinish(panel, PaintFinish.Factory);
            }
            return ok;
        }

        /// <summary>Every panel a different colour from the ones before it, some of them matte or rusty, as if from eight different scrapped cars.</summary>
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
                int wear = random.Next(4);
                if (wear < 2) job.SetFinish((PaintPanel)i, wear == 0 ? PaintFinish.Matte : PaintFinish.Rusty);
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
