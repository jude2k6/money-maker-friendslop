using Downhill.Menus;
using Downhill.Rules.Run;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    // Quick chat. Only a phrase's number is ever sent. It is over in seconds, so someone who joins isn't told.
    public partial class NetworkRun
    {
        readonly ChatLimit chatLimit = new ChatLimit(); // host only

        /// <summary>What has been said lately, muted players included.</summary>
        public ChatLog Chat { get; } = new ChatLog();

        void StartChat() => gameObject.AddComponent<ChatList>().run = this;

        /// <summary>This machine's player says something to everyone. The host drops it if that is too much at once.</summary>
        public void Say(Phrase phrase) => SayRpc((byte)phrase);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void SayRpc(byte phrase, RpcParams rpc = default)
        {
            int player = Roster.PlayerOf(rpc.Receive.SenderClientId);
            if (player == PlayerRoster.Nobody || !QuickChat.IsValid((Phrase)phrase) || !chatLimit.Allows(player, Time.timeAsDouble)) return;
            SaidRpc(player, phrase);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        void SaidRpc(int player, byte phrase) => Chat.Say(player, (Phrase)phrase, Time.unscaledTimeAsDouble);
    }
}
