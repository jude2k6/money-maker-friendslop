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
        /// <summary>What everyone is called, in order of player id. NetworkRun keeps it up to date on every machine, from the host's list.</summary>
        public static IReadOnlyList<string> Names { get; set; } = new string[0];

        public static string Player(int id, int me = PlayerRoster.Nobody) =>
            (id >= 0 && id < Names.Count && !string.IsNullOrEmpty(Names[id]) ? Names[id] : PlayerNames.Default(id)) + (id == me ? " (you)" : "");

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

        /// <summary>What to call a piece of cargo in the state it is in now.</summary>
        public static string Name(CargoItem item) => !item.uncrated ? item.Type.name : item.onTheRun ? "Escaped " + Animal(item.typeId) : "Uncrated " + Animal(item.typeId);

        static string Animal(string typeId)
        {
            switch (typeId)
            {
                case "pig": return "pig";
                default: throw new ArgumentOutOfRangeException(nameof(typeId));
            }
        }

        // ---- Stunts

        public static string Stunt(int player, StyleMove move, int dollars, int me)
        {
            string what;
            switch (move)
            {
                case StyleMove.BigAir: what = "Big air"; break;
                case StyleMove.NearMiss: what = "Near miss"; break;
                case StyleMove.Rescue: what = "Teammate rescued"; break;
                default: throw new ArgumentOutOfRangeException(nameof(move));
            }
            return player == me ? $"{what}! +${dollars}" : $"{Player(player)}: {what.ToLowerInvariant()}, +${dollars}";
        }

        // ---- Escorts

        /// <summary>What escort pay is, for the cargo board.</summary>
        public static string EscortOffer(EconomyConfig config) =>
            $"Escort pay: +{config.escortPercent}% if a teammate stays within {config.escortMetres:0} m of you for {config.escortSharePercent}% of the drive.";

        /// <summary>How an item's escort pay is coming along, for its carrier or for whoever is near it.</summary>
        /// <param name="percent">Share of the drive so far that it was escorted.</param>
        /// <param name="escort">Who is near it now, or CargoItem.Nobody.</param>
        public static string Escort(CargoItem item, int percent, int escort, EconomyConfig config, int me)
        {
            string so = $"{percent}% of the way, {(percent >= config.escortSharePercent ? $"on course for +{config.escortPercent}%" : $"needs {config.escortSharePercent}%")}";
            if (!item.IsCarriedBy(me)) return $"You're escorting {Player(item.carrierId)}'s {Name(item).ToLowerInvariant()}: {so}";
            return (escort == CargoItem.Nobody ? "Nobody is escorting you" : $"{Player(escort)} is escorting you") + $": {so}";
        }

        public static string Delivered(Delivery d, int me) => $"{Player(d.playerId, me)} delivered ${d.amount}{(d.escort > 0 ? $", ${d.escort} of it for being escorted" : "")}.";

        // ---- The incident report

        public static string Describe(Incident i, int me)
        {
            string cause = $"Cause: {What(i.cause, i.by, me)}.";
            if (i.kind == IncidentKind.Wreck)
                return $"{Player(i.owner, me)}'s car, totalled. " + (i.holder == CargoItem.Nobody ? "Nobody was driving. " : i.holder == i.owner ? "" : $"{Player(i.holder, me)} was driving. ") + cause;
            string held = $"Last held by {Player(i.holder, me)}{(i.partner == CargoItem.Nobody ? "" : " and " + Player(i.partner, me))}. ";
            string name = CargoCatalogue.Get(i.typeId).name;
            switch (i.kind)
            {
                case IncidentKind.Damaged: return $"{name}, ${i.dollars} of damage. {held}{cause}";
                case IncidentKind.Lost: return $"{name}, ${i.dollars}. {held}{cause}";
                case IncidentKind.CaughtAgain: return $"{name}, ${i.dollars}. Broke out and was caught. {held}{cause}";
                case IncidentKind.NeverCaught: return $"{name}, ${i.dollars}. Broke out and is still at large. {held}{cause}";
                default: throw new ArgumentOutOfRangeException(nameof(i));
            }
        }

        static string What(Cause cause, int by, int me)
        {
            switch (cause)
            {
                case Cause.Unknown: return "unknown";
                case Cause.Tree: return "tree";
                case Cause.Branches: return "low branches";
                case Cause.Boulder: return "boulder";
                case Cause.RollingRock: return "falling rock";
                case Cause.LoggingTruck: return "logging truck";
                case Cause.Goat: return "goat";
                case Cause.Cow: return "cow";
                case Cause.Pig: return "pig";
                case Cause.DrivenCar: return $"collision with {Player(by, me)}";
                case Cause.EmptyCar: return "a car with nobody in it";
                case Cause.Walker: return $"bumping into {Player(by, me)}, on foot";
                case Cause.OtherCargo: return "other cargo";
                case Cause.LoosePart: return "a loose car part";
                case Cause.CampProp: return "something at a camp";
                case Cause.MapEdge: return "the edge of the mountain";
                case Cause.Ground: return "the ground";
                case Cause.Fall: return "a long drop";
                case Cause.GoatRide: return "riding a goat";
                case Cause.CowRide: return "riding a cow";
                case Cause.PigRide: return "riding a pig";
                case Cause.SledRide: return "riding something with no brakes";
                case Cause.LeftBehind: return "left behind";
                case Cause.PlayerLeft: return "its carrier left the game";
                default: throw new ArgumentOutOfRangeException(nameof(cause));
            }
        }

        /// <summary>The boss's remark about the worst of it. It mocks the cause and never a player.</summary>
        public static string Remark(IncidentReport report)
        {
            if (report.incidents.Count == 0) return "Nothing went wrong. The boss suspects a cover-up.";
            switch (report.incidents[0].cause)
            {
                case Cause.Unknown: return "Nobody saw anything. Nobody ever does.";
                case Cause.Tree: return "The tree was there first. It has been there for eighty years.";
                case Cause.Branches: return "The tree would like it noted that it was reaching out.";
                case Cause.Boulder: return "The boulder has declined to comment.";
                case Cause.RollingRock: return "The mountain has been spoken to.";
                case Cause.LoggingTruck: return "The truck did honk.";
                case Cause.Goat: return "The goat has no insurance.";
                case Cause.Cow: return "The cow is fine. Thank you for asking.";
                case Cause.Pig: return "The pig regrets nothing.";
                case Cause.DrivenCar: return "It is a whole mountain. There was room for both.";
                case Cause.EmptyCar: return "It wasn't even moving with intent.";
                case Cause.Walker: return "Pedestrians. On a mountain. Honestly.";
                case Cause.OtherCargo: return "Cargo on cargo. The boss calls this efficiency.";
                case Cause.LoosePart: return "Please keep the car attached to the car.";
                case Cause.CampProp: return "The camp was the safe bit.";
                case Cause.MapEdge: return "There is a reason the mountain stops there.";
                case Cause.Ground: return "The ground remains undefeated.";
                case Cause.Fall: return "Gravity has been billed.";
                case Cause.GoatRide:
                case Cause.CowRide:
                case Cause.PigRide: return "Livestock is not an approved vehicle.";
                case Cause.SledRide: return "Approved vehicles have brakes. Mostly.";
                case Cause.LeftBehind: return "The mountain thanks you for your donation.";
                case Cause.PlayerLeft: return "Some people just walk out.";
                default: throw new ArgumentOutOfRangeException(nameof(report));
            }
        }

        public static string More(IncidentReport report) => report.more == 1 ? "And one other thing the boss would rather not read." : $"And {report.more} other things the boss would rather not read.";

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
