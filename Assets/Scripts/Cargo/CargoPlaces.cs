using Downhill.Cars;
using Downhill.Rules.Garage;

namespace Downhill.Cargo
{
    /// <summary>
    /// Which places a build has for cargo and where they are: the boot, and up to five on the roof. A long car or a
    /// cargo rack makes room for a row of two in front of the first roof place, and both together for another row.
    /// Places are numbered the same on every build, because the number is what gets synced. Plain C#, so it is tested.
    /// </summary>
    public static class CargoPlaces
    {
        public const int Boot = 0, Roof = 1, Count = 6;
        const int RowSize = 2;

        /// <summary>Deep enough for every item one person can carry, and half as wide as two crates side by side.</summary>
        const float RowDepth = 0.84f, HalfWidth = 0.43f;
        /// <summary>Middle of the roof, and its back edge, on the car as modelled.</summary>
        const float RoofMiddle = -0.38f, RoofBack = -1.22f;

        static int ExtraRows(CarBuild build) => (build.Wheelbase == Wheelbase.Long ? 1 : 0) + (build.Has(ModKind.CargoRack) ? 1 : 0);

        public static bool IsOpen(int place, CarBuild build) => place <= Roof || place <= Roof + ExtraRows(build) * RowSize;

        /// <summary>The middle of a roof place, right and forward of the car's middle, in metres.</summary>
        public static (float x, float z) OnRoof(int place, CarBuild build, StretchMap body)
        {
            // With room for one row it goes in the middle. Otherwise rows start at the back.
            if (ExtraRows(build) == 0) return (0f, body.Map(RoofMiddle));
            int row = place <= Roof ? 0 : 1 + (place - Roof - 1) / RowSize;
            float x = place <= Roof ? 0f : (place - Roof) % RowSize == 1 ? -HalfWidth : HalfWidth;
            return (x, body.Map(RoofBack) + RowDepth * (row + 0.5f));
        }
    }
}
