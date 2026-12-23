using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;

namespace Downhill.Rules.Run
{
    /// <summary>What a player can ask the host for. Sent by number.</summary>
    public enum RunRequestKind : byte { Buy, Sell, Fit, Remove, Give, ChangeWheelbase, Repair, TakeLoaner, ChipIn }

    /// <summary>One request. The host fills in who sent it, so nobody can ask in someone else's name.</summary>
    public struct RunRequest
    {
        public RunRequestKind kind;
        /// <summary>Give: who gets the mod. Repair: whose car. Not used by the rest.</summary>
        public int target;
        /// <summary>
        /// Buy: the ModKind. Sell, Fit, Remove, Give: the mod's id. ChangeWheelbase: the Wheelbase.
        /// Repair: a bit for each RepairPart, or 0 for everything. ChipIn: dollars.
        /// </summary>
        public int a;
        /// <summary>Fit: the id of the fitted mod to swap out, or 0 for none.</summary>
        public int b;
    }

    /// <summary>
    /// A whole run: RunState and every player's garage, kept in step. Lives on the host, and clients get a copy
    /// to read. Both halves record who drives a loaner, so change either through here, not directly. The
    /// exceptions are the clock, cargo and style bonuses, which the garage has no part in: use state for those.
    /// While RunState says OwnCar or Loaner, hasLoaner agrees. On foot, hasLoaner says which car was wrecked.
    /// </summary>
    public sealed class TeamRun
    {
        public readonly RunState state;
        public readonly RunGarage garage;
        public readonly GarageRules rules;
        /// <summary>By player id. Players who drop out keep theirs.</summary>
        public readonly Dictionary<int, PlayerGarage> garages = new Dictionary<int, PlayerGarage>();
        /// <summary>How the last mountain worked out, or null before the first one ends.</summary>
        public Settlement lastSettlement;
        /// <summary>Picks the next loaner's body, so that each one is a new roll.</summary>
        public int loanersIssued;

        public TeamRun(RunMode mode, ulong seed, IEnumerable<int> playerIds, EconomyConfig economy = null, GarageConfig prices = null)
            : this(new RunState(mode, seed, playerIds, economy), new RunGarage(), prices)
        {
            AddGarages();
        }

        /// <summary>For RunCodec. The garages are filled in afterwards.</summary>
        internal TeamRun(RunState state, RunGarage garage, GarageConfig prices)
        {
            this.state = state;
            this.garage = garage;
            rules = new GarageRules(prices ?? new GarageConfig(), garage);
        }

        // ---- Queries

        /// <summary>What a player can do about their car right now. Mountain means nothing.</summary>
        public GaragePlace PlaceOf(int playerId)
        {
            var player = state.FindPlayer(playerId);
            if (player == null || !player.connected || !player.arrived) return GaragePlace.Mountain;
            if (state.phase == RunPhase.Garage) return GaragePlace.Base;
            // Stop 0 is the start line, and the base opens only once the quota has been checked.
            bool atCamp = (state.phase == RunPhase.AtCamp || state.phase == RunPhase.Driving) && state.stop > 0 && !state.AtFinalStop;
            return atCamp ? GaragePlace.Camp : GaragePlace.Mountain;
        }

        /// <summary>The record of the car this player has in the world: their loaner if they have one, or else their own.</summary>
        public CarDamageSummary DamageInWorld(int playerId)
        {
            var g = garages[playerId];
            return g.hasLoaner ? g.loanerDamage : g.damage;
        }

        /// <summary>What is fitted to that car. A loaner has no mod slots, so it counts as stock.</summary>
        public CarBuild BuildInWorld(int playerId)
        {
            var g = garages[playerId];
            return g.hasLoaner ? default : CarBuild.Of(g);
        }

        /// <summary>Whether someone with this id could come in now. New players have to wait for the garage.</summary>
        public bool HasRoomFor(int playerId) =>
            state.IsOver || state.phase == RunPhase.Garage || state.FindPlayer(playerId) != null;

        // ---- Moving through the run. Each does what the RunState method of the same name does.

        public bool TryConnect(int playerId) => Step(() => state.TryConnect(playerId));
        public bool TryDisconnect(int playerId) => Step(() => state.TryDisconnect(playerId));
        public bool TryStartMountain(IEnumerable<double> stageDriveSeconds) => Step(() => state.TryStartMountain(stageDriveSeconds));
        public bool TryLeaveCamp() => Step(state.TryLeaveCamp);
        public bool TryArrive(int playerId) => Step(() => state.TryArrive(playerId));
        public bool TryFinishWithoutStragglers() => Step(state.TryFinishWithoutStragglers);

        public bool TrySettle()
        {
            Settlement settlement = null;
            if (!Step(() => state.TrySettle(out settlement))) return false;
            lastSettlement = settlement;
            rules.LeaveMountain();
            return true;
        }

        public bool TryTotalCar(int playerId)
        {
            if (!state.TryTotalCar(playerId)) return false;
            DamageInWorld(playerId).totalled = true;
            return true;
        }

        // ---- Players' requests

        /// <summary>Does what a player asked, if the rules allow it. Anything but Ok changed nothing.</summary>
        public GarageResult Handle(int playerId, RunRequest request)
        {
            var player = state.FindPlayer(playerId);
            if (player == null || !player.connected) return GarageResult.InvalidRequest;
            var mine = garages[playerId];
            var place = PlaceOf(playerId);

            switch (request.kind)
            {
                case RunRequestKind.Buy: return rules.Buy(mine, player.wallet, (ModKind)request.a, place);
                case RunRequestKind.Sell: return rules.Sell(mine, player.wallet, request.a, place);
                case RunRequestKind.Fit: return rules.Fit(mine, request.a, place, request.b == 0 ? (int?)null : request.b);
                case RunRequestKind.Remove: return rules.Remove(mine, request.a, place);
                case RunRequestKind.ChangeWheelbase: return rules.ChangeWheelbase(mine, player.wallet, (Wheelbase)request.a, place);
                case RunRequestKind.TakeLoaner: return TakeLoaner(player, place);
                case RunRequestKind.ChipIn: return state.TryChipIn(playerId, request.a) ? GarageResult.Ok : GarageResult.InvalidRequest;
                case RunRequestKind.Give:
                    if (!Together(playerId, request.target)) return GarageResult.InvalidRequest;
                    return rules.Give(mine, garages[request.target], request.a, place);
                case RunRequestKind.Repair:
                    if (!Together(playerId, request.target)) return GarageResult.InvalidRequest;
                    return Repair(player, request.target, place, Parts(request.a));
                default: return GarageResult.InvalidRequest;
            }
        }

        /// <summary>
        /// Whoever asks pays for all of the parts they picked, on their own car or a teammate's. So teammates chip
        /// in part by part, and nobody can spend someone else's money.
        /// </summary>
        GarageResult Repair(RunPlayer payer, int ownerId, GaragePlace place, ICollection<RepairPart> parts)
        {
            var owner = garages[ownerId];
            bool hadLoaner = owner.hasLoaner;
            var shares = new[] { new RepairShare(payer.wallet, rules.QuoteRepair(owner, place, parts).total) };
            var result = rules.Repair(owner, place, shares, parts);
            if (hadLoaner && !owner.hasLoaner) MustWork(state.TryReturnLoaner(ownerId));
            return result;
        }

        GarageResult TakeLoaner(RunPlayer player, GaragePlace place)
        {
            if (player.ride != Ride.OwnCar) return GarageResult.NotEligibleForLoaner;
            var result = IssueLoaner(player, arrivedOnFoot: false, place);
            if (result == GarageResult.Ok) MustWork(state.TryTakeLoaner(player.id));
            return result;
        }

        // ---- Internals

        /// <summary>RunState puts walkers in a loaner as they reach a stop, so give those players one here too.</summary>
        bool Step(Func<bool> step)
        {
            var walking = state.players.Where(p => p.ride == Ride.OnFoot).ToList();
            if (!step()) return false;
            AddGarages();
            var place = state.phase == RunPhase.Garage || state.AtFinalStop ? GaragePlace.Base : GaragePlace.Camp;
            foreach (var player in walking)
                if (player.ride == Ride.Loaner) MustWork(IssueLoaner(player, arrivedOnFoot: true, place) == GarageResult.Ok);
            return true;
        }

        GarageResult IssueLoaner(RunPlayer player, bool arrivedOnFoot, GaragePlace place)
        {
            // Offset like the cargo board's stream, to keep clear of it and of the low numbers.
            var random = SeededRandom.Stream(state.seed, 2_000_000 + loanersIssued);
            var result = rules.IssueLoaner(garages[player.id], player.wallet, arrivedOnFoot, place, random);
            if (result == GarageResult.Ok) loanersIssued++;
            return result;
        }

        void AddGarages()
        {
            foreach (var player in state.players)
                if (!garages.ContainsKey(player.id)) garages.Add(player.id, new PlayerGarage());
        }

        bool Together(int a, int b) => PlaceOf(b) != GaragePlace.Mountain && PlaceOf(a) == PlaceOf(b);

        static ICollection<RepairPart> Parts(int bits)
        {
            if (bits == 0) return null;
            return ((RepairPart[])Enum.GetValues(typeof(RepairPart))).Where(p => (bits & (1 << (int)p)) != 0).ToList();
        }

        static void MustWork(bool ok)
        {
            if (!ok) throw new InvalidOperationException("The run and the garage disagree about a loaner.");
        }
    }
}
