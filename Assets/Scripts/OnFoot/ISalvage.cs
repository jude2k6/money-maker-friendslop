using Downhill.Cars;

namespace Downhill.OnFoot
{
    /// <summary>
    /// What a player can do with parts they find, and with livestock that has run off. NetworkRun answers it on every machine for the prompts, and on the
    /// host it also does it. There is none in the solo scenes, which have no garage to put anything in.
    /// </summary>
    public interface ISalvage
    {
        /// <summary>Whether they have room for this part.</summary>
        bool CanTake(PlayerWalker walker, LoosePart part);
        void Take(PlayerWalker walker, LoosePart part);
        /// <summary>What they would get off this wreck, in words. Null for nothing.</summary>
        string NextOnWreck(PlayerWalker walker, CarController wreck);
        void Strip(PlayerWalker walker, CarController wreck);
        /// <summary>Which of their spares their car has a gap for, in words. Null for none.</summary>
        string SpareToFit(PlayerWalker walker);
        void FitSpare(PlayerWalker walker);
        /// <summary>Whether they could catch this piece of live cargo, which has run off.</summary>
        bool CanCatch(PlayerWalker walker, int cargoId);
        void Catch(PlayerWalker walker, int cargoId);
    }
}
