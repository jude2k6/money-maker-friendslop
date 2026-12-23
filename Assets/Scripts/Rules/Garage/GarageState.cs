using System;
using System.Collections.Generic;

namespace Downhill.Rules.Garage
{
    /// <summary>Where the player is. A camp is between stages, the base is between mountains.</summary>
    public enum GaragePlace { Mountain, Camp, Base }

    /// <summary>Anything but Ok means the request changed nothing.</summary>
    public enum GarageResult
    {
        Ok,
        InvalidRequest,
        /// <summary>This place doesn't offer that.</summary>
        NotAllowedHere,
        /// <summary>The player's own car is a wreck up the mountain or swapped for a loaner, which has no mod slots.</summary>
        OwnCarNotHere,
        NoSuchMod,
        CannotAfford,
        ShedFull,
        NoFreeSlot,
        /// <summary>That car already has a mod of this kind.</summary>
        DuplicateMod,
        /// <summary>This run's one cursed mod has already appeared.</summary>
        CursedModAlreadyAppeared,
        /// <summary>Only scavenged mods can be used this way.</summary>
        NotScavenged,
        NothingToRepair,
        SharesDontMatchPrice,
        NotEligibleForLoaner,
        /// <summary>Cargo too big for one car, and there is only one player to carry it.</summary>
        NeedsTwoCars,
        /// <summary>They already have as many spare wheels or doors as they can carry.</summary>
        NoRoomForSpare,
    }

    /// <summary>One physical mod. The id follows it between cars, sheds and the mountain.</summary>
    [Serializable]
    public class ModInstance
    {
        public int id;
        public ModKind kind;
        /// <summary>1 is new, 0 is wrecked. Only the sale price depends on it.</summary>
        public float condition = 1f;
        /// <summary>Picked up on the mountain, so it can be fitted at a camp and handed to a teammate.</summary>
        public bool scavenged;
    }

    /// <summary>A part of a car that can be picked up on the mountain and put back on another. Sent by number.</summary>
    public enum SparePart { Wheel, Door }

    /// <summary>One player's car, loaner and parts shed. Wallets are passed in, since the economy owns them.</summary>
    [Serializable]
    public class PlayerGarage
    {
        public Wheelbase wheelbase = Wheelbase.Medium;
        public List<ModInstance> fitted = new List<ModInstance>();
        public List<ModInstance> shed = new List<ModInstance>();
        public CarDamageSummary damage = new CarDamageSummary();
        /// <summary>Scavenged wheels and doors they have with them, by SparePart. They are worth no money.</summary>
        public int[] spares = new int[2];

        // The loaner sits beside the player's own build and never replaces it. A bool rather than a
        // nullable class, because Unity's serializer turns null into an empty object.
        public bool hasLoaner;
        public LoanerBody loanerBody;
        public CarDamageSummary loanerDamage = new CarDamageSummary();
    }

    /// <summary>What the garage remembers for the whole team during one run. Make a new one for each run.</summary>
    [Serializable]
    public class RunGarage
    {
        public int lastModId;
        public bool cursedModAppeared;
        /// <summary>Mods lying on the current mountain for anyone to pick up.</summary>
        public List<ModInstance> lostMods = new List<ModInstance>();
    }
}
