using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.Debugging;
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
    /// </summary>
    public class NetworkRun : NetworkBehaviour
    {
        [Tooltip("Drive time of each stage, seconds. Stands in until the online game is played on a generated mountain.")]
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

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref run);
                s.SerializeValue(ref clients);
                s.SerializeValue(ref players);
            }

            public bool Equals(RunSync o) =>
                o != null && run.SequenceEqual(o.run) && clients.SequenceEqual(o.clients) && players.SequenceEqual(o.players);
            public override bool Equals(object obj) => Equals(obj as RunSync);
            public override int GetHashCode() => run.Length;
        }

        readonly NetworkVariable<RunSync> sync = new NetworkVariable<RunSync>(new RunSync());
        // By itself, or it would send the whole run every second. Clients count on between updates.
        readonly NetworkVariable<float> stageClock = new NetworkVariable<float>();

        /// <summary>Who is who. Set on the host before spawning.</summary>
        public PlayerRoster Roster { get; set; }

        /// <summary>The run, or null before one starts. On clients this is a copy that is replaced on every change, so don't keep hold of it.</summary>
        public TeamRun Run { get; private set; }

        /// <summary>The host's answer to this machine's last request.</summary>
        public event Action<GarageResult> Answered;

        // Host side: the car each player has in the world, once it matches the garage's record. Damage is only
        // read from these, or a rejoining player's fresh car would wipe the damage they left with.
        readonly Dictionary<int, CarController> cars = new Dictionary<int, CarController>();
        float nextCheck;

        public override void OnNetworkSpawn()
        {
            gameObject.AddComponent<RunPanel>().run = this;
            if (IsServer) return;
            sync.OnValueChanged += OnSync;
            stageClock.OnValueChanged += OnClock;
            OnSync(null, sync.Value);
        }

        public override void OnNetworkDespawn()
        {
            sync.OnValueChanged -= OnSync;
            stageClock.OnValueChanged -= OnClock;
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
            AnswerRpc((byte)result, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void AnswerRpc(byte result, RpcParams rpc) => Answered?.Invoke((GarageResult)result);

        // ---------- Host ----------

        /// <summary>Starts a new run with everyone here now, in repaired stock cars. Replaces any run already going.</summary>
        public bool StartRun(RunMode mode)
        {
            if (!IsServer) return false;
            var here = CarsHere();
            if (here.Count == 0) return false;
            ulong seed = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0);
            Run = new TeamRun(mode, seed, here.Keys.OrderBy(id => id), prices: CarFitter.Config);
            cars.Clear();
            Check();
            return true;
        }

        public bool StartMountain() => Change(() => Run.TryStartMountain(testDriveSeconds.Select(s => (double)s)));

        /// <summary>
        /// The only way to change the run on the host. Takes in the latest damage first, and afterwards puts the
        /// result on the cars and sends it to everyone. This also undoes a build picked in the F10 panel.
        /// </summary>
        public bool Change(Func<bool> change)
        {
            if (!IsServer || Run == null) return false;
            ReadCars();
            if (!change()) return false;
            foreach (int id in cars.Keys) WriteCar(id);
            Publish();
            return true;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            if (Run != null) Run.state.Tick(Time.fixedDeltaTime);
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
            }
            Publish();
        }

        /// <summary>Tells the run who has come and gone, and gives new arrivals the car they should have.</summary>
        void MatchPlayers()
        {
            var here = CarsHere();
            foreach (var player in Run.state.players.ToList())
            {
                if (here.ContainsKey(player.id)) continue;
                cars.Remove(player.id);
                Run.TryDisconnect(player.id);
            }
            foreach (var pair in here)
            {
                if (cars.TryGetValue(pair.Key, out var known) && known == pair.Value) continue;
                Run.TryConnect(pair.Key);
                var player = Run.state.FindPlayer(pair.Key);
                if (player == null || !player.connected) continue; // they joined after the run ended, and wait for the next
                cars[pair.Key] = pair.Value;
                WriteCar(pair.Key);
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
                if (pair.Value == null) continue;
                CarDamageCopy.ToSummary(pair.Value.damage, Run.DamageInWorld(pair.Key));
                if (!pair.Value.TryGetComponent(out CarFitter fitter)) continue;
                var lost = fitter.TakeLostMods();
                foreach (var spec in CarFitter.Config.mods)
                    if (lost.Has(spec.kind)) Run.rules.LoseMod(Run.garages[pair.Key], spec.kind);
            }
        }

        // A loaner is still their own car, repaired and stock, until the loaner bodies can be driven.
        void WriteCar(int id)
        {
            var car = cars[id];
            if (car == null) return;
            CarDamageCopy.ToCar(Run.DamageInWorld(id), car.damage);
            for (int i = 0; i < CarDamageState.WheelCount; i++)
                if (car.IsDetached(i)) car.HideWheel(i);
            if (car.TryGetComponent(out CarFitter fitter)) fitter.Build = Run.BuildInWorld(id);
        }

        void Publish()
        {
            var now = new RunSync();
            if (Run != null) now.run = RunCodec.Write(Run);
            now.clients = NetworkManager.ConnectedClientsIds.Where(c => Roster.PlayerOf(c) != PlayerRoster.Nobody).ToArray();
            now.players = now.clients.Select(c => Roster.PlayerOf(c)).ToArray();
            if (!now.Equals(sync.Value)) sync.Value = now;
            stageClock.Value = Run == null ? 0f : Mathf.Floor(Run.state.stageSeconds);
        }

        // ---------- Clients ----------

        void Update()
        {
            if (IsSpawned && !IsServer && Run != null) Run.state.Tick(Time.deltaTime);
        }

        void OnSync(RunSync previous, RunSync now)
        {
            float seconds = Run != null ? Run.state.stageSeconds : stageClock.Value;
            bool sameStage = Run != null;
            int mountain = sameStage ? Run.state.mountain : 0, stop = sameStage ? Run.state.stop : 0;
            Run = now.run.Length == 0 ? null : RunCodec.Read(now.run, prices: CarFitter.Config);
            if (Run == null) return;
            // Someone buying a mod shouldn't make the clock jump back to the last whole second.
            sameStage &= Run.state.mountain == mountain && Run.state.stop == stop;
            Run.state.stageSeconds = sameStage ? seconds : stageClock.Value;
        }

        void OnClock(float previous, float now)
        {
            if (Run != null) Run.state.stageSeconds = now;
        }
    }
}
