using System;
using System.Collections.Generic;
using Downhill.Menus;
using Downhill.Radio;
using Downhill.Rules.Run;
using Unity.Netcode;

namespace Downhill.Networking
{
    // Who is here: removing a player, whose voice is whose, their names and tags, and the date for the mountain of the day.
    public partial class NetworkRun
    {
        // Set once by the host, so that playing past midnight keeps the same mountain until they host again.
        readonly NetworkVariable<int> today = new NetworkVariable<int>();
        static NetworkRun current;

        /// <summary>The host's date in UTC when they started hosting, as yyyymmdd.</summary>
        public int Today => today.Value;

        /// <summary>The player id of everyone here now.</summary>
        public IReadOnlyList<int> PlayersHere => sync.Value.players;

        /// <summary>A client's player id, or PlayerRoster.Nobody if this machine hasn't heard yet.</summary>
        public int PlayerOfClient(ulong client)
        {
            int i = Array.IndexOf(sync.Value.clients, client);
            return i < 0 ? PlayerRoster.Nobody : sync.Value.players[i];
        }

        /// <summary>What this machine multiplies a client's voice by. 0 is muted.</summary>
        public static float VoiceGain(ulong client) => current == null ? 1f : VoiceMix.Session.Gain(current.PlayerOfClient(client));

        readonly Dictionary<ulong, int> knownIds = new Dictionary<ulong, int>(); // by client, as of the last news

        /// <summary>Going on with a saved run gives players the ids they had in it. Whoever was muted has to stay so.</summary>
        void KeepVoices(RunSync now)
        {
            var moved = new Dictionary<int, int>();
            bool any = false;
            for (int i = 0; i < now.clients.Length; i++)
            {
                if (!knownIds.TryGetValue(now.clients[i], out int before)) continue;
                moved[before] = now.players[i];
                any |= before != now.players[i];
            }
            if (any)
            {
                VoiceMix.Session.Renumber(moved);
                Chat.Clear(); // or someone else would seem to have said it
            }
            knownIds.Clear();
            for (int i = 0; i < now.clients.Length; i++) knownIds[now.clients[i]] = now.players[i];
        }

        void StartCrew()
        {
            current = this;
            if (IsServer) today.Value = DailyMountain.DateOf(DateTime.UtcNow);
            gameObject.AddComponent<TeammateTags>().run = this;
        }

        void StopCrew()
        {
            if (current != this) return;
            current = null;
            VoiceMix.Session.Clear();
            knownIds.Clear();
            RunText.Names = new string[0];
        }

        /// <summary>Host only: notices who has come and gone right now, rather than at the next check.</summary>
        public void LookWhoIsHere()
        {
            if (IsServer) Check();
        }

        /// <summary>
        /// Host only: sends a player away, and keeps them out until the host stops hosting. To the run it is a
        /// disconnect like any other. The host can't remove themselves.
        /// </summary>
        public bool Kick(int playerId)
        {
            if (!IsServer) return false;
            foreach (ulong client in NetworkManager.ConnectedClientsIds)
            {
                if (client == NetworkManager.ServerClientId || Roster.PlayerOf(client) != playerId) continue;
                Roster.Ban(playerId);
                NetworkManager.DisconnectClient(client, PlayerRoster.Removed);
                return true;
            }
            return false;
        }
    }
}
