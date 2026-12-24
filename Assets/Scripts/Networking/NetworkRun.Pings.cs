using System;
using System.Collections.Generic;
using Downhill.Menus;
using Downhill.Rules.Run;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    // Marks that players place in the world for each other. PingRules has the rules, and the host the only board.
    public partial class NetworkRun
    {
        /// <summary>What is on the board, as PingBoard writes it. A class, because Netcode only syncs arrays inside one.</summary>
        public class PingSync : INetworkSerializable, IEquatable<PingSync>
        {
            public int[] whole = new int[0];
            public float[] parts = new float[0];

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref whole);
                s.SerializeValue(ref parts);
            }

            public bool Equals(PingSync o) => o != null && whole.AsSpan().SequenceEqual(o.whole) && parts.AsSpan().SequenceEqual(o.parts);
            public override bool Equals(object obj) => Equals(obj as PingSync);
            public override int GetHashCode() => whole.Length;
        }

        readonly NetworkVariable<PingSync> pings = new NetworkVariable<PingSync>(new PingSync());
        readonly PingBoard pingBoard = new PingBoard(); // host only
        int pingsTold;

        /// <summary>Every ping there is, the oldest first. A new list each time it changes.</summary>
        public IReadOnlyList<PingMark> Pings { get; private set; } = new List<PingMark>();

        void StartPings()
        {
            gameObject.AddComponent<PingControls>().run = this;
            gameObject.AddComponent<PingMarkers>().run = this;
            if (IsServer) return;
            pings.OnValueChanged += OnPings;
            OnPings(null, pings.Value);
        }

        void StopPings() => pings.OnValueChanged -= OnPings;

        void OnPings(PingSync previous, PingSync now) => Pings = PingBoard.Read(now.whole, now.parts);

        /// <summary>Where a player or their car is on this machine. False once they are gone.</summary>
        public bool FindPinged(PingOn on, int target, out Vector3 at)
        {
            at = default;
            var car = CarOf(target);
            if (car == null) return false;
            at = car.transform.position + Vector3.up;
            if (on != PingOn.Player) return on == PingOn.Car;
            if (!car.TryGetComponent(out NetworkCar them)) return false;
            at = them.VoicePoint;
            return true;
        }

        bool FindPinged(PingOn on, int target, out float x, out float y, out float z)
        {
            bool found = FindPinged(on, target, out Vector3 at);
            (x, y, z) = (at.x, at.y, at.z);
            return found;
        }

        /// <summary>Whether a player who is here could place this. The same sums on every machine, but only the host's count.</summary>
        public PingAnswer CheckPing(in PingMark p, Vector3 from)
        {
            if (!PingRules.IsValid(p)) return PingAnswer.Refused;
            int stop = Run == null ? PingRules.Nowhere : PingRules.StopAhead(Run.state);
            var layout = mountain != null ? mountain.Layout : null;
            if (stop == PingRules.Nowhere || layout == null || layout.MountainNumber != Run.state.mountain + 1) return PingAnswer.NotNow; // the generator counts from 1
            var at = new Vector3(p.x, p.y, p.z);
            if (!((at - from).magnitude <= PingRules.MostDistance)) return PingAnswer.TooFar;
            return PingRules.IsOnStage(layout, stop, mountain.ToMap(at)) ? PingAnswer.Ok : PingAnswer.OffStage;
        }

        /// <summary>This machine's player places one. The host says no by doing nothing, so check it here first.</summary>
        public void PlacePing(in PingMark p) => PingRpc((byte)p.meaning, (byte)p.on, p.target, p.x, p.y, p.z);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void PingRpc(byte meaning, byte on, int target, float x, float y, float z, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            var ping = new PingMark { player = Roster.PlayerOf(client), meaning = (PingMeaning)meaning, on = (PingOn)on, target = target, x = x, y = y, z = z };
            if (!PingRules.IsValid(ping) || !cars.TryGetValue(ping.player, out var its) || its.car == null) return;
            // Where a car or a player is, the host knows best.
            if (ping.on != PingOn.Place && !FindPinged(ping.on, target, out ping.x, out ping.y, out ping.z)) return;
            if (CheckPing(ping, its.PlayerPosition) != PingAnswer.Ok) return;
            FollowPings();
            if (pingBoard.TryAdd(ping, client, Time.timeAsDouble) == PingAnswer.Ok) TellPings();
        }

        /// <summary>On the host, whenever the run is looked over.</summary>
        void FollowPings()
        {
            pingBoard.Follow(Run, c => Roster.PlayerOf(c), FindPinged, Time.timeAsDouble);
            TellPings();
        }

        void TellPings()
        {
            if (pingsTold == pingBoard.Version) return;
            pingsTold = pingBoard.Version;
            var now = new PingSync();
            pingBoard.Write(out now.whole, out now.parts);
            pings.Value = now;
            OnPings(null, now);
        }
    }
}
