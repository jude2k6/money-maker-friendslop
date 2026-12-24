using System;
using System.Collections.Generic;
using System.Linq;

namespace Downhill.Rules.Economy
{
    /// <summary>Daily is one mountain, the same for everyone that day. Sent by number, so only add to the end.</summary>
    public enum RunMode { Season, Endless, Daily }

    public enum RunPhase
    {
        /// <summary>At the base garage, before the first mountain and between mountains.</summary>
        Garage,
        /// <summary>Whole team waiting at the current stop. Stop 0 is the start line at the top.</summary>
        AtCamp,
        /// <summary>On the way to the current stop. Some players may already be there.</summary>
        Driving,
        /// <summary>At the base with the total not yet checked: last deliveries and chipping in.</summary>
        QuotaCheck,
        Won,
        Fired,
    }

    public enum FiredReason { None, QuotaMissed, AllCarsTotalled }

    public enum Ride { OwnCar, Loaner, OnFoot }

    [Serializable]
    public class RunPlayer
    {
        public int id;
        public bool connected = true;
        /// <summary>Has reached the current stop.</summary>
        public bool arrived = true;
        public Ride ride;
        /// <summary>
        /// New to the run, and joined partway down this stage. Until they reach a stop the team doesn't wait for them
        /// or lose a bonus over them.
        /// </summary>
        public bool newcomer;
        public Wallet wallet = new Wallet();
    }

    /// <summary>
    /// One run, from the first garage to being fired or winning. Lives on the host. Every Try method
    /// may be fed a client's request: an illegal one changes nothing and returns false. It knows nothing
    /// about positions, so the caller must check that a player really is next to the thing they grab.
    /// Player ids must survive a reconnect (Netcode client ids don't), or a rejoining player loses their wallet.
    /// </summary>
    [Serializable]
    public class RunState
    {
        public RunMode mode;
        public ulong seed;
        /// <summary>The day of a Daily run as yyyymmdd, by the host's clock in UTC. 0 in the other modes.</summary>
        public int date;
        public EconomyConfig config = new EconomyConfig();
        public RunPhase phase;
        public FiredReason firedReason;
        /// <summary>0 for the first mountain.</summary>
        public int mountain;
        /// <summary>The stop the team is at, or driving to. 1 and 2 are camps, 3 is the base.</summary>
        public int stop;
        /// <summary>Seconds since the team left the previous stop. Keeps going while they are at camp.</summary>
        public float stageSeconds;
        /// <summary>How long each stage of this mountain takes at an average speed. Sets the par and storm times.</summary>
        public float[] driveSeconds = new float[0];
        public List<RunPlayer> players = new List<RunPlayer>();
        /// <summary>Cargo taken off a board and not yet delivered, carried or loose.</summary>
        public List<CargoItem> cargo = new List<CargoItem>();
        /// <summary>Cargo on offer at the current stop. One board shared by the team.</summary>
        public List<CargoItem> board = new List<CargoItem>();
        public MountainLedger ledger = new MountainLedger();
        public int nextCargoId = 1;

        /// <summary>For deserializing. Use the other constructor to start a run.</summary>
        public RunState() { }

        public RunState(RunMode mode, ulong seed, IEnumerable<int> playerIds, EconomyConfig config = null)
        {
            this.mode = mode;
            this.seed = seed;
            this.config = config ?? new EconomyConfig();
            foreach (int id in playerIds)
                if (!TryConnect(id)) throw new ArgumentException($"Can't add player {id}: negative, repeated or too many.", nameof(playerIds));
            if (players.Count == 0) throw new ArgumentException("A run needs a player.", nameof(playerIds));
        }

        // ---- Queries

        public bool IsOver => phase == RunPhase.Won || phase == RunPhase.Fired;
        public bool AtFinalStop => stop == EconomyConfig.StagesPerMountain;
        IEnumerable<RunPlayer> Connected => players.Where(p => p.connected);

        public RunPlayer FindPlayer(int playerId) => players.Find(p => p.id == playerId);
        public CargoItem FindCargo(int cargoId) => cargo.Find(c => c.id == cargoId);

        /// <summary>Everyone reaching the current stop faster than this earns the time bonus. Only while there is a stage to time.</summary>
        public float ParSeconds => driveSeconds[stop - 1] * config.parPerDriveSecond;
        /// <summary>When the storm has swept the whole stage, on the same clock.</summary>
        public float StormSeconds => driveSeconds[stop - 1] * config.stormPerDriveSecond;

        /// <summary>The storm has swept the stage, so anyone still driving or walking is in it. What that does is undecided.</summary>
        public bool StormCaughtDrivers =>
            phase == RunPhase.Driving && stageSeconds >= StormSeconds;

        /// <summary>Seconds until the storm reaches the camp. Infinite at the top and at the base, which have no time limit.</summary>
        public float StormSecondsToCamp =>
            (phase == RunPhase.Driving || phase == RunPhase.AtCamp) && stop > 0 && !AtFinalStop
                ? Math.Max(0f, StormSeconds + config.CampSeconds(mode, mountain) - stageSeconds)
                : float.PositiveInfinity;

        /// <summary>The storm has reached the camp. What that does is undecided.</summary>
        public bool StormReachedCamp => StormSecondsToCamp <= 0f;

        // ---- Host clock

        public void Tick(float seconds)
        {
            if (!(seconds >= 0f) || float.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (phase == RunPhase.Driving || (phase == RunPhase.AtCamp && stop > 0)) stageSeconds += seconds;
        }

        /// <summary>
        /// Counts how long each item on the road has had an escort: a teammate, on the road too and not carrying it
        /// themselves, close to its carrier. An item nobody carries is still on its way, without one.
        /// </summary>
        /// <param name="metresBetween">How far apart two players are, or endlessly far if they share a car.</param>
        public void TickEscorts(float seconds, Func<int, int, float> metresBetween)
        {
            if (phase != RunPhase.Driving || !(seconds > 0f)) return;
            // With someone in, cargo that has had no time on the road is off this stop's board, and waits there for the next stage.
            bool boardOpen = players.Any(p => p.arrived);
            foreach (var item in cargo)
            {
                if (boardOpen && item.roadSeconds == 0f) continue;
                var carrier = FindPlayer(item.carrierId);
                if (carrier != null && carrier.arrived) continue; // it is there
                item.roadSeconds += seconds;
                if (carrier != null && EscortOf(item, metresBetween) != CargoItem.Nobody) item.escortSeconds += seconds;
            }
        }

        /// <summary>The nearest teammate who counts as this item's escort right now, or Nobody.</summary>
        public int EscortOf(CargoItem item, Func<int, int, float> metresBetween)
        {
            int nearest = CargoItem.Nobody;
            float best = config.escortMetres;
            if (item.carrierId == CargoItem.Nobody) return nearest;
            foreach (var p in players)
            {
                if (!p.connected || p.arrived || item.IsCarriedBy(p.id)) continue;
                float metres = metresBetween(item.carrierId, p.id);
                if (!(metres <= best)) continue;
                best = metres;
                nearest = p.id;
            }
            return nearest;
        }

        // ---- Joining and leaving

        /// <summary>
        /// Brings back a dropped player, or adds a new one, at any time. Someone new to a mountain has no car on it. At a
        /// stop they get a loaner, like anyone without a car, and mid-stage they are on foot until the next one.
        /// </summary>
        public bool TryConnect(int playerId)
        {
            if (playerId < 0 || IsOver || Connected.Count() >= config.maxPlayers) return false;
            var player = FindPlayer(playerId);
            if (player == null)
            {
                bool late = phase != RunPhase.Garage;
                player = new RunPlayer { id = playerId, wallet = new Wallet(late || players.Count >= config.maxPlayers ? config.lateJoinerMoney : config.startingMoney) };
                players.Add(player);
                if (!late) return true;
                player.ride = Ride.OnFoot;
                player.arrived = false;
                player.newcomer = true;
                if (phase != RunPhase.Driving) ReachStop(player);
                return true;
            }
            if (player.connected) return false;
            player.connected = true;
            // With the team gathered at a stop they rejoin there. Mid-stage they pick up where they left off.
            if (phase != RunPhase.Driving) ReachStop(player);
            FinishStageIfEveryoneArrived(); // they may have been in already, and everyone else has gone since
            return true;
        }

        /// <summary>Their cargo is left loose for teammates, and the team stops waiting for them.</summary>
        public bool TryDisconnect(int playerId)
        {
            var player = FindPlayer(playerId);
            if (player == null || !player.connected) return false;
            player.connected = false;
            DropEverything(playerId);
            FinishStageIfEveryoneArrived();
            return true;
        }

        // ---- Moving through the run

        /// <summary>From the garage to the start line at the top of the next mountain.</summary>
        /// <param name="stageDriveSeconds">Stage.DriveSeconds for each stage of the generated mountain, top first.</param>
        public bool TryStartMountain(IEnumerable<double> stageDriveSeconds)
        {
            var times = stageDriveSeconds.Select(s => (float)s).ToArray();
            if (times.Length != EconomyConfig.StagesPerMountain || times.Any(s => !(s > 0f) || float.IsInfinity(s)))
                throw new ArgumentException("Each stage needs a drive time above zero.", nameof(stageDriveSeconds));
            if (phase != RunPhase.Garage || !Connected.Any()) return false;
            ledger = new MountainLedger { quota = config.Quota(mountain) };
            driveSeconds = times;
            stop = 0;
            stageSeconds = 0f;
            phase = RunPhase.AtCamp;
            FillBoard();
            return true;
        }

        /// <summary>Sets off for the next stop. AtCamp already means every connected player has arrived.</summary>
        public bool TryLeaveCamp()
        {
            if (phase != RunPhase.AtCamp || !Connected.Any()) return false;
            // Nobody can drive back up, so whatever nobody is carrying is gone.
            cargo.RemoveAll(c => c.carrierId == CargoItem.Nobody);
            board.Clear();
            foreach (var player in players) player.arrived = false;
            stop++;
            stageSeconds = 0f;
            phase = RunPhase.Driving;
            return true;
        }

        /// <summary>A player reaches the current stop, in a car or on foot.</summary>
        public bool TryArrive(int playerId)
        {
            var player = FindPlayer(playerId);
            if (phase != RunPhase.Driving || player == null || !player.connected || player.arrived) return false;
            // Open the board for the first one in. They can plan while the others catch up.
            if (!AtFinalStop && !players.Any(p => p.arrived)) FillBoard();
            ReachStop(player);
            FinishStageIfEveryoneArrived();
            return true;
        }

        /// <summary>
        /// Goes to the quota check without the players still on the mountain, which costs the team the full
        /// crew multiplier and the last time bonus. When to allow this is up to the caller.
        /// </summary>
        public bool TryFinishWithoutStragglers()
        {
            if (phase != RunPhase.Driving || !AtFinalStop || !Connected.Any(p => p.arrived)) return false;
            phase = RunPhase.QuotaCheck;
            return true;
        }

        /// <summary>Checks the quota, pays everyone and moves on to the garage, the win screen or being fired.</summary>
        public bool TrySettle(out Settlement settlement)
        {
            settlement = null;
            if (phase != RunPhase.QuotaCheck) return false;

            // Someone who delivered and then dropped out is still paid: the money waits in their wallet.
            var payees = players.Where(p => p.connected || ledger.DeliveredBy(p.id) > 0).ToList();
            if (payees.Count == 0) return false;
            settlement = ledger.Settle(payees.Select(p => p.id).ToList(), config);
            cargo.Clear();
            if (!settlement.quotaMet)
            {
                Fire(FiredReason.QuotaMissed);
                return true;
            }

            foreach (var pay in settlement.pay) FindPlayer(pay.playerId).wallet.Add(pay.paid);
            if (mode == RunMode.Daily || mode == RunMode.Season && mountain + 1 >= config.seasonMountains)
            {
                phase = RunPhase.Won;
                return true;
            }
            foreach (var player in players) ReachStop(player);
            mountain++;
            phase = RunPhase.Garage;
            return true;
        }

        // ---- Cars

        /// <summary>A car is wrecked: its cargo falls out and its driver walks. The run ends if nobody has a car left.</summary>
        public bool TryTotalCar(int playerId)
        {
            var player = FindPlayer(playerId);
            if (phase != RunPhase.Driving || player == null || !player.connected || player.arrived || player.ride == Ride.OnFoot) return false;
            player.ride = Ride.OnFoot;
            DropEverything(playerId);
            if (Connected.All(p => p.ride == Ride.OnFoot)) Fire(FiredReason.AllCarsTotalled);
            return true;
        }

        /// <summary>
        /// Swaps an unrepaired car for a loaner. Players who arrive on foot get one without asking.
        /// The caller checks that they can't afford the repairs, since prices belong to the garage.
        /// </summary>
        public bool TryTakeLoaner(int playerId)
        {
            var player = PlayerAtStop(playerId);
            if (player == null || player.ride != Ride.OwnCar) return false;
            player.ride = Ride.Loaner;
            return true;
        }

        /// <summary>Gives the player their own car back at the garage. The caller takes the repair money first.</summary>
        public bool TryReturnLoaner(int playerId)
        {
            var player = PlayerAtStop(playerId);
            if (phase != RunPhase.Garage || player == null || player.ride != Ride.Loaner) return false;
            player.ride = Ride.OwnCar;
            return true;
        }

        // ---- Cargo

        public bool TryTakeFromBoard(int playerId, int cargoId)
        {
            var item = board.Find(c => c.id == cargoId);
            if (item == null || PlayerAtStop(playerId) == null) return false;
            board.Remove(item);
            item.carrierId = playerId;
            cargo.Add(item);
            return true;
        }

        /// <summary>Picks up loose cargo. On foot that means one item, and nothing that needs two cars.</summary>
        public bool TryPickUp(int playerId, int cargoId)
        {
            var player = PlayerOnMountain(playerId);
            var item = FindCargo(cargoId);
            if (player == null || item == null || item.carrierId != CargoItem.Nobody || item.onTheRun) return false;
            if (player.ride == Ride.OnFoot && (item.Type.twoCar || cargo.Any(c => c.IsCarriedBy(playerId)))) return false;
            item.carrierId = playerId;
            return true;
        }

        /// <summary>Straps a second car to a two-car item someone is already carrying.</summary>
        public bool TryJoinTwoCarCargo(int playerId, int cargoId)
        {
            var player = PlayerOnMountain(playerId);
            var item = FindCargo(cargoId);
            if (player == null || player.ride == Ride.OnFoot || item == null || !item.Type.twoCar) return false;
            if (item.carrierId == CargoItem.Nobody || item.partnerId != CargoItem.Nobody || item.carrierId == playerId) return false;
            item.partnerId = playerId;
            return true;
        }

        /// <summary>Cargo fell out, or was put down for a teammate. A two-car item comes off both cars.</summary>
        public bool TryDrop(int playerId, int cargoId)
        {
            var item = FindCargo(cargoId);
            if (PlayerOnMountain(playerId) == null || item == null || !item.IsCarriedBy(playerId)) return false;
            Drop(item);
            return true;
        }

        /// <summary>
        /// The crate of live cargo gives way, once it is battered enough: whoever had it has it no longer, and it runs.
        /// The crate took the blow, so the animal is in the state the crate was about to break at.
        /// </summary>
        public bool TryBolt(int cargoId)
        {
            var item = FindCargo(cargoId);
            if (item == null || !item.Type.live || item.uncrated || item.condition > config.crateBreaksAt) return false;
            if (phase != RunPhase.Driving && phase != RunPhase.AtCamp && phase != RunPhase.QuotaCheck) return false;
            Drop(item);
            item.uncrated = item.onTheRun = true;
            item.condition = config.crateBreaksAt;
            item.payPercent = config.caughtPercent;
            return true;
        }

        /// <summary>Someone has caught a runaway and carries it, as they would anything loose. It pays less than it would have.</summary>
        public bool TryCatch(int playerId, int cargoId)
        {
            var item = FindCargo(cargoId);
            if (item == null || !item.onTheRun) return false;
            item.onTheRun = false;
            if (TryPickUp(playerId, cargoId)) return true;
            item.onTheRun = true;
            return false;
        }

        /// <summary>
        /// Hands in cargo at the stop it is bound for. Anywhere else it pays nothing and stays with its carrier. A
        /// two-car item has to still be on both cars.
        /// </summary>
        public bool TryDeliver(int playerId, int cargoId)
        {
            var item = FindCargo(cargoId);
            if (PlayerAtStop(playerId) == null || item == null || !item.IsCarriedBy(playerId) || item.destinationStop != stop) return false;
            if (item.Type.twoCar && item.partnerId == CargoItem.Nobody) return false;
            ledger.RecordDelivery(item, item.EscortPay(config));
            cargo.Remove(item);
            return true;
        }

        // ---- Money

        /// <summary>Pays a style bonus straight to the player's wallet. It doesn't count towards the quota.</summary>
        public bool TryAwardStyle(int playerId, StyleMove move)
        {
            var player = FindPlayer(playerId);
            if (phase != RunPhase.Driving || player == null || !player.connected) return false;
            player.wallet.Add(config.StyleBonus(move));
            return true;
        }

        /// <summary>Puts wallet money towards a quota the team is about to miss. Never takes more than is missing.</summary>
        public bool TryChipIn(int playerId, int amount)
        {
            var player = FindPlayer(playerId);
            if (phase != RunPhase.QuotaCheck || player == null || !player.connected) return false;
            if (amount <= 0 || amount > ledger.Shortfall(config) || !player.wallet.TrySpend(amount)) return false;
            ledger.chippedIn += amount;
            return true;
        }

        // ---- Internals

        /// <summary>The player, if they are connected and the run is on a mountain, last deliveries included. Otherwise null.</summary>
        RunPlayer PlayerOnMountain(int playerId)
        {
            var player = FindPlayer(playerId);
            return player != null && player.connected && (phase == RunPhase.Driving || phase == RunPhase.AtCamp || phase == RunPhase.QuotaCheck) ? player : null;
        }

        /// <summary>The player, if they are connected and have reached the current stop. Otherwise null.</summary>
        RunPlayer PlayerAtStop(int playerId)
        {
            var player = FindPlayer(playerId);
            return player != null && player.connected && player.arrived && !IsOver ? player : null;
        }

        static void ReachStop(RunPlayer player)
        {
            player.arrived = true;
            player.newcomer = false;
            if (player.ride == Ride.OnFoot) player.ride = Ride.Loaner;
        }

        void FinishStageIfEveryoneArrived()
        {
            // Newcomers only count if there is nobody else left.
            var crew = Connected.Where(p => !p.newcomer).ToList();
            if (crew.Count == 0) crew = Connected.ToList();
            if (phase != RunPhase.Driving || crew.Count == 0 || !crew.All(p => p.arrived)) return;
            foreach (var late in Connected.Where(p => !p.arrived).ToList())
            {
                DropEverything(late.id); // a lift to the stop is for them, not for cargo
                ReachStop(late);
            }
            if (stageSeconds < ParSeconds) ledger.timeBonus += config.stageTimeBonus;
            if (AtFinalStop) ledger.fullCrew = true;
            phase = AtFinalStop ? RunPhase.QuotaCheck : RunPhase.AtCamp;
        }

        void FillBoard()
        {
            // Offset so other systems can use low stream numbers of the same run seed without copying these rolls.
            int stream = 1_000_000 + mountain * EconomyConfig.StagesPerMountain + stop;
            board = CargoBoard.Generate(SeededRandom.Stream(seed, stream), stop, nextCargoId, config);
            nextCargoId += board.Count;
        }

        void DropEverything(int playerId)
        {
            foreach (var item in cargo)
                if (item.IsCarriedBy(playerId)) Drop(item);
        }

        static void Drop(CargoItem item)
        {
            item.carrierId = CargoItem.Nobody;
            item.partnerId = CargoItem.Nobody;
        }

        void Fire(FiredReason reason)
        {
            phase = RunPhase.Fired;
            firedReason = reason;
        }
    }
}
