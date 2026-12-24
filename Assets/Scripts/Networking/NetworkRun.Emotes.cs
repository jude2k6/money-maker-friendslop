using System.Collections.Generic;
using Downhill.Rules.Economy;
using Unity.Netcode;

namespace Downhill.Networking
{
    // Celebrating the money.
    public partial class NetworkRun
    {
        readonly HashSet<int> yetToCelebrate = new HashSet<int>(); // on the host: who was paid and still has the payout in front of them

        /// <summary>On the host, after the quota check: everyone who was paid may celebrate, once.</summary>
        void OwePayday()
        {
            yetToCelebrate.Clear();
            var settlement = Run.lastSettlement;
            if (settlement == null || !settlement.quotaMet) return;
            foreach (var pay in settlement.pay) if (pay.paid > 0) yetToCelebrate.Add(pay.playerId);
        }

        /// <summary>This machine's player can see the game again after a payday. The host knows whether there is anything to celebrate.</summary>
        public void CelebratePayday() => CelebrateRpc();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void CelebrateRpc(RpcParams rpc = default)
        {
            int player = Roster.PlayerOf(rpc.Receive.SenderClientId);
            if (Run == null || !yetToCelebrate.Remove(player) || Run.state.phase != RunPhase.Garage && Run.state.phase != RunPhase.Won) return;
            if (cars.TryGetValue(player, out var its) && its.boarding != null && its.boarding.Walker != null) its.boarding.Walker.Emotes.Celebrate();
        }
    }
}
