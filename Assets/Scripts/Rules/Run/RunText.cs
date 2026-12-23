using System;
using System.Collections.Generic;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;

namespace Downhill.Rules.Run
{
    /// <summary>The run in words, for the screens. Kept with the rules so that tests notice anything without a text.</summary>
    public static class RunText
    {
        /// <summary>Players have no names yet.</summary>
        public static string Player(int id, int me = PlayerRoster.Nobody) => $"Player {id + 1}" + (id == me ? " (you)" : "");

        /// <summary>Minutes and seconds, such as 2:05. Never below zero.</summary>
        public static string Clock(float seconds)
        {
            int s = (int)Math.Ceiling(Math.Max(0f, Math.Min(seconds, 35999f)));
            return $"{s / 60}:{s % 60:00}";
        }

        /// <summary>
        /// The stage's clock against par and the storm, or null when nobody is on their way. Once the whole team is in a
        /// camp the storm in the world clears, so this goes with it. What the storm does is undecided, so it only says when.
        /// </summary>
        public static string StageClock(RunState s)
        {
            if (s.phase != RunPhase.Driving) return null;
            float toCamp = s.StormSecondsToCamp, behind = s.StormSeconds - s.stageSeconds;
            string storm = behind > 0f ? $"Storm in {Clock(behind)}" : "The storm has caught up"
                + (float.IsInfinity(toCamp) ? "" : toCamp <= 0f ? ".  The storm has reached the camp" : $".  Storm reaches the camp in {Clock(toCamp)}");
            return $"{Clock(s.stageSeconds)} (par {Clock(s.ParSeconds)}).  {storm}";
        }

        public static string Stop(int stop) => stop == 0 ? "the start line" : stop == EconomyConfig.StagesPerMountain ? "the base" : $"camp {stop}";

        /// <summary>Why the host said no.</summary>
        public static string Refusal(RunRequestKind asked, GarageResult answer)
        {
            switch (answer)
            {
                case GarageResult.Ok: return "";
                case GarageResult.NotAllowedHere: return asked == RunRequestKind.TakeLoaner ? "There are no loaners here." : "You can't do that here.";
                case GarageResult.OwnCarNotHere: return "That car isn't here. It is a wreck, or swapped for a loaner, which has no mod slots.";
                case GarageResult.NoSuchMod: return "That mod isn't there any more.";
                case GarageResult.CannotAfford: return asked == RunRequestKind.PledgeRepair ? "You can't afford that on top of your other pledges." : "You can't afford that.";
                case GarageResult.ShedFull: return asked == RunRequestKind.Give ? "Their parts shed is full." : "Your parts shed is full. Fit or sell something first.";
                case GarageResult.NoFreeSlot: return "Both mod slots are full. Swap one out instead.";
                case GarageResult.DuplicateMod: return "Your car already has one of those.";
                case GarageResult.CursedModAlreadyAppeared: return "There is only one of those in a run, and it has already turned up.";
                case GarageResult.NotScavenged: return "Only parts scavenged on the mountain can be used that way.";
                case GarageResult.NothingToRepair: return "There is nothing to fix on that car here.";
                case GarageResult.SharesDontMatchPrice: return "The price has just changed. Try again.";
                case GarageResult.NotEligibleForLoaner: return "Loaners are for players who arrive on foot or can't pay for their repairs.";
                case GarageResult.NeedsTwoCars: return "That is too big for one car.";
                case GarageResult.NoRoomForSpare: return asked == RunRequestKind.GiveSpare ? "They can't carry any more of those." : "You can't carry any more of those.";
                default: return Invalid(asked);
            }
        }

        // What has usually happened when a screen that only offers sensible things gets this answer.
        static string Invalid(RunRequestKind asked)
        {
            switch (asked)
            {
                case RunRequestKind.TakeCargo: return "That has already been taken, or you aren't at the board.";
                case RunRequestKind.ChipIn: return "The quota doesn't need that much any more, or you don't have it.";
                case RunRequestKind.PledgeRepair: return "They have moved on, or the pledges so far are for other parts.";
                case RunRequestKind.Repair:
                case RunRequestKind.Give: return "They aren't here with you.";
                case RunRequestKind.ChangeWheelbase: return "That is the wheelbase you have.";
                case RunRequestKind.GiveSpare: return "They aren't here with you, or you have none left.";
                default: return "That can't be done right now.";
            }
        }

        public static string Part(RepairPart part)
        {
            switch (part)
            {
                case RepairPart.Axle: return "Bent axle";
                case RepairPart.Steering: return "Jammed steering";
                case RepairPart.Brakes: return "Fading brakes";
                case RepairPart.WheelFL: return "Front left wheel";
                case RepairPart.WheelFR: return "Front right wheel";
                case RepairPart.WheelRL: return "Rear left wheel";
                case RepairPart.WheelRR: return "Rear right wheel";
                case RepairPart.Windshield: return "Windshield";
                case RepairPart.Door: return "Doors and panels";
                case RepairPart.Totalled: return "Getting a wreck running";
                default: throw new ArgumentOutOfRangeException(nameof(part));
            }
        }

        /// <summary>A mountain's modifiers, named.</summary>
        public static string Modifiers(MountainModifiers modifiers)
        {
            var names = new List<string>();
            foreach (MountainModifiers m in Enum.GetValues(typeof(MountainModifiers)))
                if (m != MountainModifiers.None && (modifiers & m) != 0) names.Add(Modifier(m));
            return names.Count == 0 ? "nothing special" : string.Join(", ", names);
        }

        static string Modifier(MountainModifiers modifier)
        {
            switch (modifier)
            {
                case MountainModifiers.Fog: return "fog";
                case MountainModifiers.Ice: return "ice";
                case MountainModifiers.Night: return "night";
                case MountainModifiers.Rockslides: return "rockslides";
                case MountainModifiers.LoggingTruck: return "a logging truck";
                default: throw new ArgumentOutOfRangeException(nameof(modifier));
            }
        }

        public static string Spare(SparePart part) => part == SparePart.Wheel ? "wheel" : "door";

        public static string Loaner(LoanerBody body)
        {
            switch (body)
            {
                case LoanerBody.MilkFloat: return "milk float";
                case LoanerBody.GolfCart: return "golf cart";
                case LoanerBody.Hearse: return "hearse";
                default: throw new ArgumentOutOfRangeException(nameof(body));
            }
        }

        public static string About(Wheelbase wheelbase)
        {
            switch (wheelbase)
            {
                case Wheelbase.Short: return "Sharp turning and fits through trees. Twitchy at speed and flips easily.";
                case Wheelbase.Medium: return "Does everything okay. Nothing great.";
                case Wheelbase.Long: return "Stable at speed, carries more and tows well. Clumsy, and bottoms out on crests.";
                default: throw new ArgumentOutOfRangeException(nameof(wheelbase));
            }
        }

        /// <summary>The good and the bad of a mod, from the design spec.</summary>
        public static string About(ModKind mod)
        {
            switch (mod)
            {
                case ModKind.RearBallast: return "Grip on steep drops. Vague steering on gravel.";
                case ModKind.FrontBallast: return "Sharp turn-in. Nosedives off jumps.";
                case ModKind.LiftKit: return "Clears rocks and stumps. Rolls over more easily.";
                case ModKind.LoweredSuspension: return "Planted and fast on the trail. Scrapes on everything off it.";
                case ModKind.RollCage: return "Survives crashes. Heavy, slower and takes longer to stop.";
                case ModKind.BigTires: return "Grip on loose ground. Sluggish, heavy steering.";
                case ModKind.CargoRack: return "Carries more. Cargo catches on branches.";
                case ModKind.ReinforcedAxles: return "Much harder to bend. Stiff and bouncy.";
                case ModKind.Winch: return "Better towing, and pulls you out of ditches. Extra weight up front.";
                case ModKind.StrippedInterior: return "Light and fast. Every hit does extra damage.";
                case ModKind.RocketBooster: return "Huge speed. Misfires at random.";
                default: throw new ArgumentOutOfRangeException(nameof(mod));
            }
        }

        public static string Title(AwardKind award)
        {
            switch (award)
            {
                case AwardKind.MostValuableDriver: return "Most valuable driver";
                case AwardKind.WorstDriver: return "Worst driver";
                case AwardKind.LeadFoot: return "Lead foot";
                case AwardKind.Hiker: return "Keen hiker";
                case AwardKind.SoftTouch: return "Soft touch";
                default: throw new ArgumentOutOfRangeException(nameof(award));
            }
        }

        /// <summary>What they won it for.</summary>
        public static string Reason(Award award)
        {
            string times = award.amount == 1 ? "once" : award.amount == 2 ? "twice" : award.amount + " times";
            switch (award.kind)
            {
                case AwardKind.MostValuableDriver: return $"delivered ${award.amount} of cargo";
                case AwardKind.WorstDriver: return award.amount == 1 ? "totalled a car" : $"totalled {award.amount} cars";
                case AwardKind.LeadFoot: return $"first to a stop {times}";
                case AwardKind.Hiker: return $"turned up without a car {times}";
                case AwardKind.SoftTouch: return $"spent ${award.amount} helping the crew";
                default: throw new ArgumentOutOfRangeException(nameof(award));
            }
        }
    }
}
