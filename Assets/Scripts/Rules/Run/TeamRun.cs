using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;

namespace Downhill.Rules.Run
{
    /// <summary>What a player can ask the host for. Sent by number.</summary>
    public enum RunRequestKind : byte { Buy, Sell, Fit, Remove, Give, ChangeWheelbase, Repair, TakeLoaner, ChipIn, PledgeRepair, TakeCargo, GiveSpare }

    /// <summary>One request. The host fills in who sent it, so nobody can ask in someone else's name.</summary>
    public struct RunRequest
    {
        public RunRequestKind kind;
        /// <summary>Give, GiveSpare: who gets it. Repair, PledgeRepair: whose car. Not used by the rest.</summary>
        public int target;
        /// <summary>
        /// Buy: the ModKind. Sell, Fit, Remove, Give: the mod's id. ChangeWheelbase: the Wheelbase.
        /// Repair: a bit for each RepairPart, or 0 for everything. ChipIn: dollars. PledgeRepair: the most to
        /// pay, or 0 to back out. TakeCargo: the id of an item on the board. GiveSpare: the SparePart.
        /// </summary>
        public int a;
        /// <summary>Fit: the id of the fitted mod to swap out, or 0 for none. PledgeRepair: the parts, as Repair's a.</summary>
        public int b;
    }

    /// <summary>
    /// A whole run: RunState and every player's garage, kept in step. Lives on the host, and clients get a copy
    /// to read. Both halves record who drives a loaner, so change either through here, not directly. The
    /// exceptions are the clock, cargo and style bonuses, which the garage has no part in: use state for those.
    /// While RunState says OwnCar or Loaner, hasLoaner agrees. On foot, hasLoaner says which car was wrecked. A newcomer
    /// is on foot too, but has wrecked nothing: their own car is whole, and waits for them at the base.
    /// </summary>
    public sealed partial class TeamRun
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
        /// <summary>What each player has done all run, for the awards at the end. By player id.</summary>
        public readonly Dictionary<int, PlayerTally> tallies = new Dictionary<int, PlayerTally>();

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

        /// <summary>That car's body and what is fitted to it. A loaner has no mod slots.</summary>
        public CarBuild BuildInWorld(int playerId)
        {
            var g = garages[playerId];
            return g.hasLoaner ? CarBuild.Of(g.loanerBody) : CarBuild.Of(g);
        }

        /// <summary>
        /// Whether someone with this id could come in now. New players can at any time, unless they may really be a
        /// player who dropped out and hasn't been missed yet: coming in as someone new would cost them all they have.
        /// Before the first mountain nobody has anything to lose.
        /// </summary>
        /// <param name="mayBeDropout">Someone with their token still seems to be here. See PlayerRoster.IsHere.</param>
        public bool HasRoomFor(int playerId, bool mayBeDropout) =>
            state.IsOver || !mayBeDropout || state.FindPlayer(playerId) != null || state.phase == RunPhase.Garage && state.mountain == 0;

        // ---- Moving through the run. Each does what the RunState method of the same name does.

        public bool TryConnect(int playerId) => Step(() => state.TryConnect(playerId));
        public bool TryDisconnect(int playerId) => Step(() => state.TryDisconnect(playerId));
        public bool TryStartMountain(IEnumerable<double> stageDriveSeconds) => Step(() => state.TryStartMountain(stageDriveSeconds));
        public bool TryLeaveCamp() => Step(state.TryLeaveCamp);

        /// <param name="leftCarBehind">They walked in from a car that still runs. They get a loaner like anyone on
        /// foot, and their own car is waiting at the base with whatever damage it had.</param>
        /// <param name="rodeIn">They came as someone's passenger, so they didn't walk.</param>
        public bool TryArrive(int playerId, bool leftCarBehind = false, bool rodeIn = false)
        {
            var ride = state.FindPlayer(playerId)?.ride;
            // Someone alone would always be first.
            bool first = state.players.Count(p => p.connected) > 1 && !state.players.Any(p => p.arrived);
            if (!Step(() => state.TryArrive(playerId))) return false;
            if (first) tallies[playerId].firstIn++;
            if (!rodeIn && (leftCarBehind || ride == Ride.OnFoot)) tallies[playerId].walkedIn++;
            if (!leftCarBehind || ride == Ride.OnFoot) return true; // Step has given a walker theirs
            var player = state.FindPlayer(playerId);
            MustWork(IssueLoaner(player, arrivedOnFoot: true, state.AtFinalStop ? GaragePlace.Base : GaragePlace.Camp) == GarageResult.Ok);
            if (ride == Ride.OwnCar) MustWork(state.TryTakeLoaner(playerId));
            return true;
        }

        public bool TryFinishWithoutStragglers() => Step(state.TryFinishWithoutStragglers);

        public bool TrySettle()
        {
            Settlement settlement = null;
            if (!Step(() => state.TrySettle(out settlement))) return false;
            lastSettlement = settlement;
            CountDeliveries();
            rules.LeaveMountain();
            return true;
        }

        public bool TryTotalCar(int playerId)
        {
            if (!state.TryTotalCar(playerId)) return false;
            DamageInWorld(playerId).totalled = true;
            tallies[playerId].wrecks++;
            if (state.IsOver) CountDeliveries(); // nobody will settle this mountain
            return true;
        }

        /// <summary>Once per mountain, when it ends one way or the other.</summary>
        void CountDeliveries()
        {
            foreach (var player in state.players) tallies[player.id].delivered += state.ledger.DeliveredBy(player.id);
        }

        /// <summary>
        /// Makes the run agree with the world about who has an item, or that nobody does. If the rules won't let
        /// this player have it, it ends up with nobody and this returns false: take it off them in the world too.
        /// </summary>
        public bool TrySetCarrier(int cargoId, int playerId)
        {
            var item = state.FindCargo(cargoId);
            if (item == null) return false;
            if (item.carrierId == playerId) return true;
            if (item.carrierId != CargoItem.Nobody && !state.TryDrop(item.carrierId, cargoId)) return false;
            return playerId == CargoItem.Nobody || state.TryPickUp(playerId, cargoId);
        }

        /// <summary>
        /// The same for a two-car item, which can be strapped to one car, two or none. It doesn't matter which
        /// of them is named first.
        /// </summary>
        public bool TrySetCarriers(int cargoId, int a, int b)
        {
            var item = state.FindCargo(cargoId);
            if (item == null || !item.Type.twoCar) return false;
            if (a == b) b = CargoItem.Nobody;
            if (a == CargoItem.Nobody) (a, b) = (b, a);
            if (item.carrierId == a && item.partnerId == b || item.carrierId == b && item.partnerId == a) return true;
            // Someone who only gains a partner stays the carrier.
            if (b != CargoItem.Nobody && item.carrierId == b) (a, b) = (b, a);
            if (item.carrierId == a && item.partnerId == CargoItem.Nobody) return state.TryJoinTwoCarCargo(b, cargoId);
            if (item.carrierId != CargoItem.Nobody && !state.TryDrop(item.carrierId, cargoId)) return false;
            if (a == CargoItem.Nobody) return true;
            return state.TryPickUp(a, cargoId) && (b == CargoItem.Nobody || state.TryJoinTwoCarCargo(b, cargoId));
        }

        // ---- Players' requests

        /// <summary>Does what a player asked, if the rules allow it. Anything but Ok changed nothing.</summary>
        public GarageResult Handle(int playerId, RunRequest request)
        {
            var result = Do(playerId, request);
            if (result == GarageResult.Ok) UpdateRepairs();
            return result;
        }

        GarageResult Do(int playerId, RunRequest request)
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
                case RunRequestKind.ChipIn:
                    if (!state.TryChipIn(playerId, request.a)) return GarageResult.InvalidRequest;
                    tallies[playerId].helped += request.a;
                    return GarageResult.Ok;
                case RunRequestKind.Give:
                    if (!Together(playerId, request.target)) return GarageResult.InvalidRequest;
                    return rules.Give(mine, garages[request.target], request.a, place);
                case RunRequestKind.Repair:
                    if (!Together(playerId, request.target)) return GarageResult.InvalidRequest;
                    return Repair(player, request.target, place, Parts(request.a));
                case RunRequestKind.PledgeRepair:
                    if (!Together(playerId, request.target)) return GarageResult.InvalidRequest;
                    return Pledge(player, request.target, place, request.a, request.b);
                case RunRequestKind.GiveSpare:
                    if (!Together(playerId, request.target)) return GarageResult.InvalidRequest;
                    return rules.GiveSpare(mine, garages[request.target], (SparePart)request.a, place);
                case RunRequestKind.TakeCargo: return TakeCargo(playerId, request.a);
                default: return GarageResult.InvalidRequest;
            }
        }

        GarageResult TakeCargo(int playerId, int cargoId)
        {
            var item = state.board.Find(c => c.id == cargoId);
            // Alone they could only ever lose it. Everyone at a stop has a car, so it is enough to count players.
            if (item != null && item.Type.twoCar && state.players.Count(p => p.connected) < 2) return GarageResult.NeedsTwoCars;
            return state.TryTakeFromBoard(playerId, cargoId) ? GarageResult.Ok : GarageResult.InvalidRequest;
        }

        GarageResult TakeLoaner(RunPlayer player, GaragePlace place)
        {
            if (player.ride != Ride.OwnCar) return GarageResult.NotEligibleForLoaner;
            var result = IssueLoaner(player, arrivedOnFoot: false, place);
            if (result == GarageResult.Ok) MustWork(state.TryTakeLoaner(player.id));
            return result;
        }

        // ---- Internals

        /// <summary>RunState puts walkers, and anyone new to the mountain, in a loaner at a stop, so give those players one here too.</summary>
        bool Step(Func<bool> step)
        {
            var driving = state.players.Where(p => p.ride != Ride.OnFoot).ToList();
            if (!step()) return false;
            AddGarages();
            var place = state.phase == RunPhase.Garage || state.AtFinalStop ? GaragePlace.Base : GaragePlace.Camp;
            foreach (var player in state.players.Except(driving))
                if (player.ride == Ride.Loaner) MustWork(IssueLoaner(player, arrivedOnFoot: true, place) == GarageResult.Ok);
            UpdateRepairs();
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
            {
                if (!garages.ContainsKey(player.id)) garages.Add(player.id, new PlayerGarage());
                if (!tallies.ContainsKey(player.id)) tallies.Add(player.id, new PlayerTally());
            }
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
