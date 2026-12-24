using System;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.OnFoot;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Networks a piece of cargo. The host simulates it and owns it, whoever is carrying it: picking it up is a
    /// button press on the player's NetworkWalker. Loose, clients see its position through NetworkTransform. Held,
    /// they are told by whom, and each keeps it on its own copy of the holder so it never lags behind them.
    /// </summary>
    [RequireComponent(typeof(WorldCargo))]
    public class NetworkCargo : NetworkBehaviour
    {
        const byte Loose = 0, InHands = 1, FirstSlot = 2, LetFall = byte.MaxValue;

        /// <summary>Who holds it and where, sent together so they can't disagree.</summary>
        public struct HoldSync : INetworkSerializable, IEquatable<HoldSync>
        {
            /// <summary>Loose, LetFall if it is loose because it was thrown, dropped or knocked away, InHands, or FirstSlot and up for a place on a car.</summary>
            public byte place;
            /// <summary>How many quarters it is turned in their arms or on the car.</summary>
            public byte turn;
            public NetworkObjectReference holder;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref place);
                s.SerializeValue(ref turn);
                holder.NetworkSerialize(s);
            }

            public bool Equals(HoldSync o) => place == o.place && turn == o.turn && holder.Equals(o.holder);
            public override bool Equals(object obj) => obj is HoldSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(place, turn, holder);
        }

        /// <summary>Which cars each end of a two-car item is strapped to.</summary>
        public struct StrapSync : INetworkSerializable, IEquatable<StrapSync>
        {
            /// <summary>For each end, 1 if it is strapped on, plus 2 if that is to the car's front. The second end is shifted up by 2.</summary>
            public byte ends;
            public NetworkObjectReference first, second;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref ends);
                first.NetworkSerialize(s);
                second.NetworkSerialize(s);
            }

            public bool Equals(StrapSync o) => ends == o.ends && first.Equals(o.first) && second.Equals(o.second);
            public override bool Equals(object obj) => obj is StrapSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(ends, first, second);
        }

        /// <summary>Which of the run's items it is, or all 0 for one that isn't part of a run. Never changes.</summary>
        public struct ItemSync : INetworkSerializable, IEquatable<ItemSync>
        {
            public int id, value, destination;
            public bool uncrated;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref id);
                s.SerializeValue(ref value);
                s.SerializeValue(ref destination);
                s.SerializeValue(ref uncrated);
            }

            public bool Equals(ItemSync o) => id == o.id && value == o.value && destination == o.destination && uncrated == o.uncrated;
            public override bool Equals(object obj) => obj is ItemSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(id, value, destination, uncrated);
        }

        readonly NetworkVariable<ItemSync> item = new NetworkVariable<ItemSync>();
        readonly NetworkVariable<HoldSync> hold = new NetworkVariable<HoldSync>();
        readonly NetworkVariable<StrapSync> straps = new NetworkVariable<StrapSync>();
        readonly NetworkVariable<float> condition = new NetworkVariable<float>(1f);

        WorldCargo cargo;
        NetworkTransform net;
        bool sendsPlace = true; // host only
        bool placed; // on clients: it has been where the host says at least once, so from now on it is seen to change hands

        void Awake()
        {
            cargo = GetComponent<WorldCargo>();
            net = GetComponent<NetworkTransform>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) // before the spawn goes out, so joiners start with the truth
            {
                item.Value = new ItemSync { id = cargo.item.id, value = cargo.item.value, destination = cargo.item.destinationStop, uncrated = cargo.item.uncrated };
                Publish();
                return;
            }
            cargo.Simulate = false;
            cargo.item.id = item.Value.id;
            cargo.item.value = item.Value.value;
            cargo.item.destinationStop = item.Value.destination;
            cargo.item.uncrated = item.Value.uncrated;
            Show();
        }

        void FixedUpdate()
        {
            if (IsSpawned && IsServer) Publish();
        }

        // Checked every frame rather than on change: for someone who just joined, the holder may not have arrived yet.
        void Update()
        {
            if (IsSpawned && !IsServer) Show();
        }

        // Setting a NetworkVariable to an equal value sends nothing, so this is cheap.
        void Publish()
        {
            condition.Value = cargo.item.condition;
            var holder = cargo.Carrier != null ? (Component)cargo.Carrier : cargo.Car;
            // A holder who is leaving the game is despawned a moment before they are gone, and can't be referred to.
            bool held = holder != null && holder.TryGetComponent(out NetworkObject o) && o.IsSpawned;
            hold.Value = held
                ? new HoldSync { place = (byte)(cargo.Carrier != null ? InHands : FirstSlot + cargo.Slot), turn = (byte)cargo.Turn, holder = holder.GetComponent<NetworkObject>() }
                : new HoldSync { place = cargo.LetFall ? LetFall : Loose };
            SendPlace(!held);
            if (cargo.Straps == null) return;
            var tied = new StrapSync();
            for (int end = 0; end < CargoStraps.Ends; end++)
            {
                var car = cargo.Straps.CarAt(end);
                if (car == null || !car.TryGetComponent(out NetworkObject on) || !on.IsSpawned) continue;
                tied.ends |= (byte)((cargo.Straps.IsFrontHitch(end) ? 3 : 1) << end * 2);
                if (end == 0) tied.first = on;
                else tied.second = on;
            }
            straps.Value = tied;
        }

        /// <summary>
        /// Held, every machine works out for itself where it is, so its place needn't be sent 30 times a second for as long
        /// as its holder moves. Once let go it starts again from there, at once, rather than sliding over from where it was
        /// picked up.
        /// </summary>
        void SendPlace(bool on)
        {
            if (net == null || on == sendsPlace) return;
            sendsPlace = on;
            net.SyncPositionX = net.SyncPositionY = net.SyncPositionZ = on;
            net.SyncRotAngleX = net.SyncRotAngleY = net.SyncRotAngleZ = on;
            if (on) net.Teleport(cargo.Body.position, cargo.Body.rotation, transform.localScale);
        }

        void Show()
        {
            cargo.item.condition = condition.Value;
            if (cargo.Straps != null)
            {
                var tied = straps.Value;
                for (int end = 0; end < CargoStraps.Ends; end++)
                {
                    int how = tied.ends >> end * 2 & 3;
                    CarController car = null;
                    if (how != 0 && (end == 0 ? tied.first : tied.second).TryGet(out NetworkObject on)) on.TryGetComponent(out car);
                    cargo.Straps.ShowRemote(end, car, how == 3);
                }
            }
            var h = hold.Value;
            if (h.place == Loose || h.place == LetFall)
            {
                if (!cargo.IsLoose) cargo.Release(Vector3.zero, h.place == Loose);
                placed = true;
            }
            else if (!h.holder.TryGet(out NetworkObject holder)) { } // not here yet
            else if (h.place == InHands)
            {
                if (!holder.TryGetComponent(out WalkerHands hands)) return;
                if (cargo.Carrier != hands) cargo.PutInHands(hands, !placed, h.turn);
                else cargo.TurnTo(h.turn);
                placed = true;
            }
            else if (holder.TryGetComponent(out CarCargo car))
            {
                if (cargo.Car != car || cargo.Slot != h.place - FirstSlot) cargo.PutOnCar(car, h.place - FirstSlot, !placed, h.turn);
                placed = true;
            }
        }
    }
}
