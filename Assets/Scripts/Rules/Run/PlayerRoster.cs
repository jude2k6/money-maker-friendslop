using System.Collections.Generic;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// Gives each player an id that survives a reconnect, for as long as the host keeps hosting. Netcode hands out
    /// a new client id every time, so players also send a token that their machine makes up once and keeps.
    /// Tokens are only ever sent to the host, since anyone who knew one could take that player's place.
    /// </summary>
    public sealed class PlayerRoster
    {
        public const int Nobody = -1;
        /// <summary>What a player the host has removed is told, then and if they try to come back.</summary>
        public const string Removed = "The host removed you from the game. You can't rejoin it.";

        sealed class Seat
        {
            public string token;
            public bool taken;
            public ulong client;
        }

        // A player's id is their place in this list.
        readonly List<Seat> seats = new List<Seat>();
        readonly HashSet<int> banned = new HashSet<int>();

        /// <summary>The id this token would get back, or Nobody if it would be a new player.</summary>
        public int IdFor(string token) => Resolve(ref token);

        /// <summary>Seats a client who is joining and returns their player id.</summary>
        public int Sit(ulong client, string token)
        {
            Leave(client);
            int id = Resolve(ref token);
            if (id == Nobody)
            {
                id = seats.Count;
                seats.Add(new Seat { token = token });
            }
            seats[id].taken = true;
            seats[id].client = client;
            return id;
        }

        /// <summary>Their seat is kept for when they come back.</summary>
        public void Leave(ulong client)
        {
            int id = PlayerOf(client);
            if (id != Nobody) seats[id].taken = false;
        }

        /// <summary>Keeps this player out for as long as this roster lasts, which is as long as the host hosts.</summary>
        public void Ban(int id)
        {
            if (id >= 0 && id < seats.Count) banned.Add(id);
        }

        /// <summary>Whether this token would get a banned player's seat.</summary>
        public bool Banned(string token) => banned.Contains(IdFor(token));

        public int PlayerOf(ulong client) => seats.FindIndex(s => s.taken && s.client == client);

        /// <summary>
        /// Two copies of the game on one machine send the same token. The second one gets the next seat along,
        /// under "token#2", and so on.
        /// </summary>
        int Resolve(ref string token)
        {
            string first = token;
            for (int copy = 2; ; copy++)
            {
                string wanted = token;
                int id = seats.FindIndex(s => s.token == wanted);
                if (id == Nobody || !seats[id].taken) return id;
                token = first + "#" + copy;
            }
        }
    }
}
