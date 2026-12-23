using Downhill.World;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Sends the host's animals, rockslides and logging truck to the clients, all through this one object: a network
    /// object each would cost far more. Ten times a second it sends what is moving, unreliably, as the next message
    /// makes up for a lost one. It never sends which mountain: NetworkRun and the seed do that. Sits on the same
    /// object as NetworkRun.
    /// </summary>
    public class NetworkMountainLife : NetworkBehaviour
    {
        [Tooltip("Seconds between sends.")]
        public float interval = 0.1f;
        [Tooltip("Seconds between sends when there is nothing to say.")]
        public float quietInterval = 1f;

        readonly LifeNews news = new LifeNews(); // the host's to fill, or a client's to read into
        ushort sequence;
        bool heardAny;
        float sentAt;

        public override void OnNetworkSpawn() => MountainLife.Remote = !IsServer;

        public override void OnNetworkDespawn() => MountainLife.Remote = false;

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || Time.time - sentAt < interval) return;
            var life = MountainLife.Current;
            if (life == null || life.Layout == null || NetworkManager.ConnectedClientsIds.Count < 2) return; // nobody but the host
            life.Report(news);
            if (news.entries.Count == 0 && !news.truck && Time.time - sentAt < quietInterval) return;
            sentAt = Time.time;
            news.sequence = ++sequence;
            for (int from = 0; from == 0 || from < news.entries.Count; from += LifeCodec.MostEntries) NewsRpc(LifeCodec.Pack(news, from));
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Unreliable)]
        void NewsRpc(byte[] packet)
        {
            if (MountainLife.Current == null || !LifeCodec.TryUnpack(packet, news)) return;
            // Older than the newest seen (with wrap-around). Equal is the rest of the same news.
            if (heardAny && (short)(news.sequence - sequence) < 0) return;
            heardAny = true;
            sequence = news.sequence;
            MountainLife.Current.Hear(news);
        }
    }
}
