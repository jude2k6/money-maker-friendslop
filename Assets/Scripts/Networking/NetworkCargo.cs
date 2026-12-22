using System;
using Downhill.Cargo;
using Downhill.OnFoot;
using Unity.Netcode;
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
        const byte Loose = 0, InHands = 1, FirstSlot = 2;

        /// <summary>Who holds it and where, sent together so they can't disagree.</summary>
        public struct HoldSync : INetworkSerializable, IEquatable<HoldSync>
        {
            /// <summary>Loose, InHands, or FirstSlot and up for a place on a car.</summary>
            public byte place;
            public NetworkObjectReference holder;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref place);
                holder.NetworkSerialize(s);
            }

            public bool Equals(HoldSync o) => place == o.place && holder.Equals(o.holder);
            public override bool Equals(object obj) => obj is HoldSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(place, holder);
        }

        readonly NetworkVariable<HoldSync> hold = new NetworkVariable<HoldSync>();
        readonly NetworkVariable<float> condition = new NetworkVariable<float>(1f);

        WorldCargo cargo;

        void Awake() => cargo = GetComponent<WorldCargo>();

        public override void OnNetworkSpawn()
        {
            if (IsServer) { Publish(); return; } // before the spawn goes out, so joiners start with the truth
            cargo.Simulate = false;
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
                ? new HoldSync { place = (byte)(cargo.Carrier != null ? InHands : FirstSlot + cargo.Slot), holder = holder.GetComponent<NetworkObject>() }
                : default;
        }

        void Show()
        {
            cargo.item.condition = condition.Value;
            var h = hold.Value;
            if (h.place == Loose)
            {
                if (!cargo.IsLoose) cargo.Release(Vector3.zero);
            }
            else if (!h.holder.TryGet(out NetworkObject holder)) { } // not here yet
            else if (h.place == InHands)
            {
                if (holder.TryGetComponent(out WalkerHands hands) && cargo.Carrier != hands) cargo.PutInHands(hands);
            }
            else if (holder.TryGetComponent(out CarCargo car) && (cargo.Car != car || cargo.Slot != h.place - FirstSlot))
            {
                cargo.PutOnCar(car, h.place - FirstSlot);
            }
        }
    }
}
