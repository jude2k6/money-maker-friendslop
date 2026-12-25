using System;
using Downhill.Cars;
using Downhill.OnFoot;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Tells everyone what a loose part is. The host simulates it, and each machine copies its look from its own copy of
    /// the car it came off. NetworkRun makes them.
    /// </summary>
    [RequireComponent(typeof(LoosePart))]
    public class NetworkLoosePart : NetworkBehaviour
    {
        public struct PartSync : INetworkSerializable, IEquatable<PartSync>
        {
            public byte kind, index;
            public NetworkObjectReference car;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref kind);
                s.SerializeValue(ref index);
                car.NetworkSerialize(s);
            }

            public bool Equals(PartSync o) => kind == o.kind && index == o.index && car.Equals(o.car);
            public override bool Equals(object obj) => obj is PartSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(kind, index, car);
        }

        readonly NetworkVariable<PartSync> from = new NetworkVariable<PartSync>();
        readonly NetworkVariable<bool> claimable = new NetworkVariable<bool>(true);
        readonly NetworkVariable<bool> loose = new NetworkVariable<bool>(); // see Sled.Loose

        /// <summary>Set on the host before spawning. Null for a ride.</summary>
        public NetworkObject Car { get; set; }

        const float WaitForCar = 3f; // seconds, for someone who has just joined

        LoosePart part;
        float waited;

        void Awake() => part = GetComponent<LoosePart>();

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                var now = new PartSync { kind = (byte)part.kind, index = (byte)part.index };
                if (Car != null && Car.IsSpawned) now.car = Car;
                from.Value = now;
                claimable.Value = part.Claimable;
                return;
            }
            part.Simulate = false;
            part.kind = (PartKind)from.Value.kind;
            part.index = from.Value.index;
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer)
            {
                claimable.Value = part.Claimable;
                if (part.Sled != null) loose.Value = part.Sled.Loose;
                return;
            }
            part.Claimable = claimable.Value;
            if (part.Sled != null) part.Sled.ShowLoose(loose.Value);
            if (part.Shown) return;
            waited += Time.deltaTime;
            if (part.kind == PartKind.Ride) part.Show(null);
            else if (from.Value.car.TryGet(out NetworkObject car)) part.Show(car.gameObject);
            else if (waited > WaitForCar) part.Show(NetworkManager.NetworkConfig.PlayerPrefab); // its car has left the game
        }
    }
}
