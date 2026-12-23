using System;

namespace Downhill.Rules.Garage
{
    /// <summary>
    /// What is fitted to a car: its wheelbase and which mods, packed into one number so it is trivial to send.
    /// 0 is the stock car. Which slot a mod sits in isn't kept, because it never matters.
    /// Mods are stored by their place in ModKind, so only add to the end of that list. A loaner is a build too, with
    /// its body in the top four bits and nothing else, as it can't be changed.
    /// </summary>
    [Serializable]
    public struct CarBuild : IEquatable<CarBuild>
    {
        const int FirstModBit = 2, BodyShift = 28;

        public uint packed;

        public CarBuild(uint packed) => this.packed = packed;

        public static CarBuild Of(PlayerGarage player)
        {
            var build = new CarBuild { Wheelbase = player.wheelbase };
            foreach (var mod in player.fitted) build = build.With(mod.kind);
            return build;
        }

        public static CarBuild Of(LoanerBody body) => new CarBuild(((uint)body + 1) << BodyShift);

        /// <summary>Which loaner this is, or null for a player's own car.</summary>
        public LoanerBody? Loaner => packed >> BodyShift == 0 ? (LoanerBody?)null : (LoanerBody)((packed >> BodyShift) - 1);

        /// <summary>In the lowest two bits, shifted round so that 0 is Medium.</summary>
        public Wheelbase Wheelbase
        {
            get => (Wheelbase)(((packed & 3) + 1) % 3);
            set => packed = packed & ~3u | ((uint)value + 2) % 3;
        }

        public bool Has(ModKind kind) => (packed & Bit(kind)) != 0;
        public CarBuild With(ModKind kind) => new CarBuild(packed | Bit(kind));
        public CarBuild Without(ModKind kind) => new CarBuild(packed & ~Bit(kind));

        public int ModCount
        {
            get
            {
                int count = 0;
                for (uint bits = (packed & (1u << BodyShift) - 1) >> FirstModBit; bits != 0; bits &= bits - 1) count++;
                return count;
            }
        }

        /// <summary>The same build without mods that don't exist or that have no slot to go in. A loaner that doesn't exist is the stock car.</summary>
        public CarBuild Checked(GarageConfig config)
        {
            if (Loaner is LoanerBody body) return Enum.IsDefined(typeof(LoanerBody), body) ? Of(body) : default;
            var ok = new CarBuild { Wheelbase = Wheelbase };
            foreach (var spec in config.mods)
                if (Has(spec.kind) && ok.ModCount < config.modSlots) ok = ok.With(spec.kind);
            return ok;
        }

        static uint Bit(ModKind kind) => 1u << (FirstModBit + (int)kind);

        public bool Equals(CarBuild other) => packed == other.packed;
        public override bool Equals(object obj) => obj is CarBuild other && Equals(other);
        public override int GetHashCode() => packed.GetHashCode();
    }
}
