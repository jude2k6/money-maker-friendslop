using System;
using Downhill.Rules.Run;
using Unity.Netcode;

namespace Downhill.Networking
{
    // Saying you are ready to set off. ReadyCheck has the rules. Setting off never waits for it.
    public partial class NetworkRun
    {
        public class ReadySync : INetworkSerializable, IEquatable<ReadySync>
        {
            /// <summary>What it is about, from ReadyCheck.PlaceOf. News of the run can get here first, and then nobody is ready yet.</summary>
            public int place = ReadyCheck.Nowhere;
            /// <summary>The ids of the players who are ready.</summary>
            public int[] players = new int[0];

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref place);
                s.SerializeValue(ref players);
            }

            public bool Equals(ReadySync o) => o != null && place == o.place && players.AsSpan().SequenceEqual(o.players);
            public override bool Equals(object obj) => Equals(obj as ReadySync);
            public override int GetHashCode() => HashCode.Combine(place, players.Length);
        }

        readonly NetworkVariable<ReadySync> ready = new NetworkVariable<ReadySync>(new ReadySync());
        readonly ReadyCheck readyCheck = new ReadyCheck(); // host only

        /// <summary>This player has said they are ready to leave the stop the run is at.</summary>
        public bool IsReady(int player) => Run != null && ready.Value.place == ReadyCheck.PlaceOf(Run.state) && Array.IndexOf(ready.Value.players, player) >= 0;

        /// <summary>This machine's player is ready, or not after all.</summary>
        public void SayReady(bool isReady)
        {
            if (Run != null) SayReadyRpc(isReady, ReadyCheck.PlaceOf(Run.state));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void SayReadyRpc(bool isReady, int place, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            readyCheck.Follow(Run, c => Roster.PlayerOf(c));
            readyCheck.Say(Roster.PlayerOf(client), client, isReady, place);
            TellReady();
        }

        /// <summary>On the host, whenever the run is sent out.</summary>
        void FollowReady()
        {
            readyCheck.Follow(Run, c => Roster.PlayerOf(c));
            TellReady();
        }

        void TellReady()
        {
            var now = new ReadySync { place = readyCheck.Place, players = readyCheck.Ready };
            if (!now.Equals(ready.Value)) ready.Value = now;
        }
    }
}
