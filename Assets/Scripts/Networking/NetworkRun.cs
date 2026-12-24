using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Debugging;
using Downhill.Menus;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Runs the game's rules online. The host owns the one real TeamRun: it copies damage between the cars and the
    /// garage, and fits each car's build. Clients get a copy of the whole run to read whenever it changes, and
    /// ask for things with <see cref="Request"/>. NetSession spawns one of these when hosting starts.
    /// NetworkRun.World.cs has the part that ties the run to cars, cargo and camps, NetworkRun.Salvage.cs has parts
    /// lying on the mountain, and NetworkRun.Road.cs watches what happens on the way down.
    /// </summary>
    public partial class NetworkRun : NetworkBehaviour
    {
        [Tooltip("Drive time of each stage, seconds. Only used in a scene that can't build a mountain, where nobody can arrive anywhere either.")]
        public float[] testDriveSeconds = { 90f, 90f, 90f };
        [Tooltip("How often the host looks for players coming and going and for new damage, seconds.")]
        public float checkInterval = 0.25f;

        /// <summary>The packed run, empty before one starts, and which client is which player. A class, because Netcode only syncs arrays inside one.</summary>
        public class RunSync : INetworkSerializable, IEquatable<RunSync>
        {
            public byte[] run = new byte[0];
            public ulong[] clients = new ulong[0];
            /// <summary>Player ids, in the same order as clients.</summary>
            public int[] players = new int[0];
            /// <summary>What everyone who has been here is called, gone or not. See PlayerNames.Pack. Never null, which can't be sent.</summary>
            public string names = "";

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref run);
                s.SerializeValue(ref clients);
                s.SerializeValue(ref players);
                s.SerializeValue(ref names);
            }

            public bool Equals(RunSync o) =>
                o != null && run.SequenceEqual(o.run) && clients.SequenceEqual(o.clients) && players.SequenceEqual(o.players) && names == o.names;
            public override bool Equals(object obj) => Equals(obj as RunSync);
            public override int GetHashCode() => run.Length;
        }

        readonly NetworkVariable<RunSync> sync = new NetworkVariable<RunSync>(new RunSync());
        // By itself, or it would send the whole run every second. Clients count on between updates.
        readonly NetworkVariable<float> stageClock = new NetworkVariable<float>();
        readonly NetworkVariable<bool> preparing = new NetworkVariable<bool>();

        /// <summary>Who is who. Set on the host before spawning.</summary>
        public PlayerRoster Roster { get; set; }

        /// <summary>The run, or null before one starts. On clients this is a copy that is replaced on every change, so don't keep hold of it.</summary>
        public TeamRun Run { get; private set; }

        /// <summary>The host's answer to one of this machine's requests. LastAnswered says which kind it was.</summary>
        public event Action<GarageResult> Answered;
        public RunRequestKind LastAnswered { get; private set; }

        // Raised on every machine. Someone who joins isn't told about what happened before.
        /// <summary>Something in the run is different. Read it all again from Run.</summary>
        public event Action Changed;
        public event Action<RunPhase> PhaseChanged;
        /// <summary>Gives the player's id, as does CarTotalled.</summary>
        public event Action<int> PlayerArrived;
        public event Action<int> CarTotalled;
        public event Action<Delivery> CargoDelivered;

        /// <summary>The next mountain is being built, and the team goes up when it's ready. They are still at the garage.</summary>
        public bool Preparing => preparing.Value;
        /// <summary>The mountain being played on, or null in a scene built before there was one.</summary>
        public NetworkMountain Mountain => mountain;

        // Host side: the car each player has in the world, once it matches the garage's record. Damage is only
        // read from these, or a rejoining player's fresh car would wipe the damage they left with.
        readonly Dictionary<int, PlayerCar> cars = new Dictionary<int, PlayerCar>();
        readonly RunWatcher watcher = new RunWatcher();
        NetworkMountain mountain;
        float nextCheck;

        public override void OnNetworkSpawn()
        {
            mountain = GetComponent<NetworkMountain>();
            gameObject.AddComponent<RunPanel>().run = this;
            gameObject.AddComponent<RunScreens>().run = this;
            gameObject.AddComponent<NetworkStorm>().run = this;
            gameObject.AddComponent<UnstuckPrompt>().run = this;
            gameObject.AddComponent<RouteStrip>().run = this;
            gameObject.AddComponent<SpectateCamera>().run = this;
            gameObject.AddComponent<CareerKeeper>().run = this;
            StartSalvage();
            StartCrew();
            StartPings();
            StartChat();
            if (IsServer) StartSave();
            if (IsServer) return;
            sync.OnValueChanged += OnSync;
            stageClock.OnValueChanged += OnClock;
            OnSync(null, sync.Value);
        }

        public override void OnNetworkDespawn()
        {
            StopSalvage();
            StopCrew();
            StopPings();
            sync.OnValueChanged -= OnSync;
            stageClock.OnValueChanged -= OnClock;
            foreach (var its in cars.Values) its.Forget();
            cars.Clear();
        }

        /// <summary>This machine's player id, or PlayerRoster.Nobody.</summary>
        public int LocalPlayer
        {
            get
            {
                int i = Array.IndexOf(sync.Value.clients, NetworkManager.LocalClientId);
                return i < 0 ? PlayerRoster.Nobody : sync.Value.players[i];
            }
        }

        /// <summary>A player's own car on this machine, or null if they aren't here.</summary>
        public CarController CarOf(int playerId)
        {
            int i = Array.IndexOf(sync.Value.players, playerId);
            if (i < 0) return null;
            foreach (var car in CarController.All)
                if (car.TryGetComponent(out NetworkObject o) && o.IsSpawned && o.IsPlayerObject && o.OwnerClientId == sync.Value.clients[i]) return car;
            return null;
        }

        void Tell()
        {
            watcher.Look(Run);
            Changed?.Invoke();
            if (watcher.PhaseChanged) PhaseChanged?.Invoke(Run.state.phase);
            foreach (int id in watcher.Totalled) CarTotalled?.Invoke(id);
            foreach (int id in watcher.Arrived) PlayerArrived?.Invoke(id);
            foreach (var delivery in watcher.Delivered) CargoDelivered?.Invoke(delivery);
        }

        // ---------- Requests: anyone to host ----------

        /// <summary>Asks the host for something. The answer arrives through <see cref="Answered"/>.</summary>
        public void Request(RunRequest r) => RequestRpc((byte)r.kind, r.target, r.a, r.b);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void RequestRpc(byte kind, int target, int a, int b, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            var result = GarageResult.InvalidRequest;
            if (Run != null)
                Change(() => (result = Run.Handle(Roster.PlayerOf(client), new RunRequest { kind = (RunRequestKind)kind, target = target, a = a, b = b })) == GarageResult.Ok);
            AnswerRpc(kind, (byte)result, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void AnswerRpc(byte kind, byte result, RpcParams rpc)
        {
            LastAnswered = (RunRequestKind)kind;
            Answered?.Invoke((GarageResult)result);
        }

        // ---------- Host ----------

        /// <summary>Starts a new run with everyone here now, in repaired stock cars. Replaces any run already going.</summary>
        /// <param name="replaceSaved">The host has agreed to lose the saved one. See ReplacesSaved.</param>
        public bool StartRun(RunMode mode, bool replaceSaved = false)
        {
            if (!IsServer || ReplacesSaved(mode) && !replaceSaved) return false;
            var here = CarsHere();
            if (here.Count == 0) return false;
            ulong seed = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0);
            if (mode == RunMode.Daily) seed = DailyMountain.Seed(Today);
            var fresh = new TeamRun(mode, seed, here.Keys.OrderBy(id => id), prices: CarFitter.Config);
            if (mode == RunMode.Daily) fresh.state.date = Today;
            Begin(fresh);
            return true;
        }

        void Begin(TeamRun run)
        {
            preparing.Value = false;
            if (onMountain) TakeToWaitingSpots();
            Run = run;
            foreach (var its in cars.Values) its.Forget();
            cars.Clear();
            yetToCelebrate.Clear();
            unstuckAt.Clear(); // going on with a saved run can give someone else the same id
            pingBoard.Clear(); // for the same reason
            chatLimit.Clear();
            report.Value = new ReportSync(); // the last run's
            Check();
        }

        /// <summary>
        /// Has everyone build the next mountain. The team is taken to the top of it once it's there. Watch Preparing.
        /// </summary>
        public bool StartMountain()
        {
            if (!IsServer || Run == null || Run.state.phase != RunPhase.Garage || preparing.Value) return false;
            if (mountain == null || !mountain.CanBuild)
            {
                Debug.LogWarning("This scene can't build a mountain, so the run is played without one. Run Downhill > Build Test Scenes.", this);
                return SetOffUp(testDriveSeconds.Select(s => (double)s));
            }
            if (onMountain) TakeToWaitingSpots(); // the one they are standing on is about to go
            mountain.Begin(Run.state.seed, Run.state.mountain + 1); // the generator counts from 1
            preparing.Value = true;
            return true;
        }

        void CheckMountain()
        {
            if (!preparing.Value) return;
            if (mountain.Failed)
            {
                Debug.LogError("The mountain couldn't be built. The team stays at the garage.", this);
                preparing.Value = false;
            }
            else if (mountain.TeamReady)
            {
                preparing.Value = false;
                onMountain = true;
                onMountain = SetOffUp(mountain.Layout.Stages.Select(s => s.DriveSeconds));
            }
        }

        bool SetOffUp(IEnumerable<double> driveSeconds)
        {
            lastSeen.Clear();
            if (!Change(() => Run.TryStartMountain(driveSeconds))) return false;
            ClearLooseCargo();
            NewRoad();
            return true;
        }

        /// <summary>Sets off for the next stop, once the next stage is there to drive on.</summary>
        public bool LeaveCamp() => Run != null && NextStageReady && Change(Run.TryLeaveCamp);

        /// <summary>On the host: there is a stage to set off on.</summary>
        public bool NextStageReady => Run != null && (!onMountain || mountain.StagesReady > Run.state.stop);

        /// <summary>
        /// On the host: players whose own machine is still building the next stage. LeaveCamp doesn't wait for them,
        /// as one stuck machine would hold everyone up. They get a notice instead of a view until it's there.
        /// </summary>
        public IEnumerable<int> StillBuilding => Run == null || mountain == null || !(onMountain || Preparing)
            ? Enumerable.Empty<int>()
            : mountain.Behind(Preparing ? 1 : Run.state.stop + 1).Select(c => Roster.PlayerOf(c)).Where(id => id != PlayerRoster.Nobody);

        /// <summary>To the quota check without whoever is still on the last stage. When to offer it is up to the caller.</summary>
        public bool FinishWithoutStragglers() => Run != null && Change(Run.TryFinishWithoutStragglers);

        /// <summary>Checks the quota and pays everyone. TeamRun.lastSettlement then has the details.</summary>
        public bool Settle()
        {
            if (Run == null || !Change(Run.TrySettle)) return false;
            OwePayday();
            return true;
        }

        /// <summary>
        /// The only way to change the run on the host. Takes in the latest damage and who holds what first, and
        /// afterwards puts the result in the world and sends it to everyone. This also undoes a build picked in the F10 panel.
        /// </summary>
        public bool Change(Func<bool> change)
        {
            if (!IsServer || Run == null) return false;
            ReadCars();
            ReadCargo();
            if (!change()) return false;
            foreach (int id in cars.Keys) WriteCar(id);
            MatchWorld();
            Publish();
            return true;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            if (Run != null)
            {
                Run.state.Tick(Time.fixedDeltaTime);
                WatchRoad();
                TotalWrecks();
            }
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + checkInterval;
            Check();
        }

        void Check()
        {
            if (Run != null)
            {
                MatchPlayers();
                ReadCars();
                ReadCargo();
                CheckMountain();
                FetchNewcomers();
                CheckArrivals();
                CheckDeliveries();
                MatchWorld();
                RememberPlaces();
            }
            CheckSalvage();
            Publish();
        }

        /// <summary>Tells the run who has come and gone, and gives new arrivals the car they should have.</summary>
        void MatchPlayers()
        {
            var here = CarsHere();
            bool someoneLeft = false;
            foreach (var player in Run.state.players.ToList())
            {
                if (here.ContainsKey(player.id)) continue;
                if (cars.TryGetValue(player.id, out var left)) left.Forget();
                cars.Remove(player.id);
                if (!someoneLeft) ReadCars(); // or damage from before this would be put down to a loaner they get now
                someoneLeft |= Run.TryDisconnect(player.id);
            }
            if (someoneLeft)
            {
                // That may have ended the stage, and given a newcomer a loaner.
                DropLeftCargo();
                foreach (int id in cars.Keys) WriteCar(id);
            }
            foreach (var pair in here)
            {
                if (cars.TryGetValue(pair.Key, out var known) && known.car == pair.Value) continue;
                Run.TryConnect(pair.Key);
                var player = Run.state.FindPlayer(pair.Key);
                if (player == null || !player.connected) continue; // they joined after the run ended, and wait for the next
                known?.Forget();
                cars[pair.Key] = new PlayerCar(pair.Value);
                WriteCar(pair.Key);
                PlaceRejoined(pair.Key);
            }
        }

        /// <summary>Every player's own car by player id. Not the wreck, which nobody drives.</summary>
        Dictionary<int, CarController> CarsHere()
        {
            var here = new Dictionary<int, CarController>();
            foreach (var car in CarController.All)
            {
                if (!car.TryGetComponent(out NetworkObject o) || !o.IsSpawned || !o.IsPlayerObject) continue;
                int id = Roster.PlayerOf(o.OwnerClientId);
                if (id != PlayerRoster.Nobody) here[id] = car;
            }
            return here;
        }

        void ReadCars()
        {
            foreach (var pair in cars)
            {
                var car = pair.Value.car;
                if (car == null) continue;
                CarDamageCopy.ToSummary(car.damage, Run.DamageInWorld(pair.Key));
                if (!car.TryGetComponent(out CarFitter fitter)) continue;
                var lost = fitter.TakeLostMods();
                foreach (var spec in CarFitter.Config.mods)
                    if (lost.Has(spec.kind)) Run.rules.LoseMod(Run.garages[pair.Key], spec.kind);
            }
        }

        // A loaner is still the same car to the network. The build gives it another body.
        void WriteCar(int id)
        {
            var car = cars[id].car;
            if (car == null) return;
            CarDamageCopy.ToCar(Run.DamageInWorld(id), car.damage);
            for (int i = 0; i < CarDamageState.WheelCount; i++)
                if (car.IsDetached(i)) car.HideWheel(i);
            if (car.TryGetComponent(out CarFitter fitter)) fitter.Build = Run.BuildInWorld(id);
        }

        void Publish()
        {
            FileReport();
            FollowReady(); // along with the run, or another run's answers would show for a moment
            FollowPings();
            var now = new RunSync();
            if (Run != null) now.run = RunCodec.Write(Run);
            now.clients = NetworkManager.ConnectedClientsIds.Where(c => Roster.PlayerOf(c) != PlayerRoster.Nobody).ToArray();
            now.players = now.clients.Select(c => Roster.PlayerOf(c)).ToArray();
            now.names = PlayerNames.Pack(Roster.Names);
            KeepSaved(); // before anyone hears of it
            stageClock.Value = Run == null ? 0f : Mathf.Floor(Run.state.stageSeconds);
            if (now.Equals(sync.Value)) return;
            sync.Value = now;
            KeepVoices(now);
            RunText.Names = PlayerNames.Unpack(now.names);
            Tell();
        }

        // ---------- Clients ----------

        void Update()
        {
            if (!IsSpawned || IsServer || Run == null) return;
            Run.state.Tick(Time.deltaTime);
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + checkInterval; // rather than on change, as their car may arrive after the news
            foreach (var player in Run.state.players)
            {
                var car = CarOf(player.id);
                if (car != null && car.TryGetComponent(out CarBoarding boarding)) boarding.Wrecked = player.ride == Ride.OnFoot;
            }
        }

        void OnSync(RunSync previous, RunSync now)
        {
            KeepVoices(now);
            RunText.Names = PlayerNames.Unpack(now.names);
            float seconds = Run != null ? Run.state.stageSeconds : stageClock.Value;
            bool sameStage = Run != null;
            int mountain = sameStage ? Run.state.mountain : 0, stop = sameStage ? Run.state.stop : 0;
            Run = now.run.Length == 0 ? null : RunCodec.Read(now.run, prices: CarFitter.Config);
            if (Run == null) { Tell(); return; }
            // Someone buying a mod shouldn't make the clock jump back to the last whole second.
            sameStage &= Run.state.mountain == mountain && Run.state.stop == stop;
            Run.state.stageSeconds = sameStage ? seconds : stageClock.Value;
            Tell();
        }

        void OnClock(float previous, float now)
        {
            if (Run != null) Run.state.stageSeconds = now;
        }
    }
}
