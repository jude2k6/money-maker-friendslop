using Downhill.Cars;
using Downhill.Rules.Garage;

namespace Downhill.Cargo
{
    /// <summary>
    /// Which places a build has for cargo and where they are: the boot, and up to five on the roof. A long car or a
    /// cargo rack makes room for a row of two in front of the first roof place, and both together for another row.
    /// Loaners have a place or two of their own. Places are numbered the same on every build, because the number is what gets synced. Plain C#, so it is tested.
    /// </summary>
    public static class CargoPlaces
    {
        public const int Boot = 0, Roof = 1, Count = 6;
        const int RowSize = 2;

        /// <summary>Deep enough for every item one person can carry, and half as wide as two crates side by side.</summary>
        const float RowDepth = 0.84f, HalfWidth = 0.43f;

        /// <summary>Whether an item this deep can go there. They all can as they are, but not always once turned sideways.</summary>
        /// <param name="frontEdge">It may hang off the back.</param>
        public static bool TakesDepth(float depth, bool frontEdge) => frontEdge || depth <= RowDepth + 0.05f; // a crate is a hair deeper

        static int ExtraRows(CarBuild build) => (build.Wheelbase == Wheelbase.Long ? 1 : 0) + (build.Has(ModKind.CargoRack) ? 1 : 0);

        public static bool IsOpen(int place, CarBuild build) => build.Loaner is LoanerBody body ? place <= Roof && (place == Roof || body != LoanerBody.GolfCart) : place <= Roof || place <= Roof + ExtraRows(build) * RowSize;

        /// <summary>
        /// A place on a loaner: where the bottom of the item goes, up and forward of the car's middle, in metres, and
        /// whether that is its front edge instead of its middle. No name means this loaner doesn't have it.
        /// </summary>
        /// <param name="shape">Its measurements, if they aren't the usual ones.</param>
        public static (string name, float y, float z, bool frontEdge) OnLoaner(int place, LoanerBody body, BodyShape shape = null)
        {
            shape ??= BodyShape.Of(body);
            if (place != Boot) return ("roof", shape.roofHeight, shape.roofMiddle, false);
            return IsOpen(Boot, CarBuild.Of(body)) ? ("back of the roof", shape.bootHeight, shape.bootFront, true) : default;
        }

        /// <summary>The middle of a roof place, right and forward of the car's middle, in metres.</summary>
        public static (float x, float z) OnRoof(int place, CarBuild build, StretchMap body, BodyShape shape = null)
        {
            shape ??= BodyShape.Own;
            // With room for one row it goes in the middle. Otherwise rows start at the back.
            if (ExtraRows(build) == 0) return (0f, body.Map(shape.roofMiddle));
            int row = place <= Roof ? 0 : 1 + (place - Roof - 1) / RowSize;
            float x = place <= Roof ? 0f : (place - Roof) % RowSize == 1 ? -HalfWidth : HalfWidth;
            return (x, body.Map(shape.roofBack) + RowDepth * (row + 0.5f));
        }
    }
}
