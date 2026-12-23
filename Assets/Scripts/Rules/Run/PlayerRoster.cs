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

        /// <summary>
        /// Someone with this token seems to be here now. That is a second copy of the game on their machine, or a player
        /// who has dropped out without the connection noticing yet.
        /// </summary>
        public bool IsHere(string token) => seats.Exists(s => s.token == token && s.taken);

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

        /// <summary>
        /// Whether this token comes from a banned player's machine. Any copy of the game there counts, and so does a
        /// seat that still looks taken, or they could come back as someone new before the host has seen them go.
        /// </summary>
        public bool Banned(string token)
        {
            foreach (int id in banned) if (Machine(seats[id].token) == Machine(token)) return true;
            return false;
        }

        /// <summary>The token without what tells copies of the game on one machine apart: "#2" from here, or "/2" from NetSession.</summary>
        static string Machine(string token)
        {
            int end = token.IndexOfAny(new[] { '#', '/' });
            return end < 0 ? token : token.Substring(0, end);
        }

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
