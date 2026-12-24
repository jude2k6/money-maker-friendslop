using System.Collections.Generic;
using System.Linq;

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
        /// <summary>How many car colours there are to give out: one for each player who can be here at once.</summary>
        public const int Colors = 4;
        /// <summary>What a player the host has removed is told, then and if they try to come back.</summary>
        public const string Removed = "The host removed you from the game. You can't rejoin it.";

        sealed class Seat
        {
            public string token;
            /// <summary>Which start of the game they last came from. See JoinRequest.launch.</summary>
            public string launch;
            public string name;
            /// <summary>What they asked to be called, which someone else may have had already.</summary>
            public string asked;
            public int color;
            public bool taken;
            public ulong client;
        }

        // A player's id is their place in this list.
        readonly List<Seat> seats = new List<Seat>();
        readonly HashSet<int> banned = new HashSet<int>();

        /// <summary>The id this token would get back, or Nobody if it would be a new player.</summary>
        public int IdFor(string token, string launch = null) => Resolve(ref token, launch);

        /// <summary>What everyone who has been here is called, in order of player id.</summary>
        public IEnumerable<string> Names => seats.Select(s => s.name);

        /// <summary>
        /// Which of the car colours a client has. It stays with the player when they come back, unless someone here has
        /// been given it since. Player ids can't be used for this, as they go past 4 when players come and go.
        /// </summary>
        public int ColorOf(ulong client)
        {
            int id = PlayerOf(client);
            return id == Nobody ? 0 : seats[id].color;
        }

        /// <summary>
        /// The connection that a player who is joining still seems to have from before, or null. One start of the game
        /// only has one connection at a time, so if it is back then the old one is dead.
        /// </summary>
        public ulong? DeadConnection(string token, string launch)
        {
            int id = FromLaunch(token, launch);
            return id != Nobody && seats[id].taken ? seats[id].client : (ulong?)null;
        }

        /// <summary>
        /// Someone with this token seems to be here now. That is a second copy of the game on their machine, or a player
        /// who has dropped out without the connection noticing yet.
        /// </summary>
        public bool IsHere(string token) => seats.Exists(s => s.token == token && s.taken);

        /// <summary>How many players have a seat now. Someone who has just been let in counts, though Netcode only lists them from the next frame.</summary>
        public int Here => seats.Count(s => s.taken);

        /// <summary>Seats a client who is joining and returns their player id.</summary>
        /// <param name="name">What they would like to be called. See PlayerNames.Pick.</param>
        public int Sit(ulong client, string token, string launch = null, string name = null)
        {
            Leave(client);
            int id = Resolve(ref token, launch);
            if (id == Nobody)
            {
                id = seats.Count;
                seats.Add(new Seat { token = token, color = Nobody });
            }
            var seat = seats[id];
            seat.color = PickColor(seat);
            seat.asked = name;
            PickName(id);
            seat.launch = launch;
            seat.taken = true;
            seat.client = client;
            return id;
        }

        void PickName(int id) => seats[id].name = PlayerNames.Pick(seats[id].asked, id, seats.Where(s => s != seats[id]).Select(s => s.name));

        /// <summary>
        /// Everyone's seat, for a saved run. The tokens in it mustn't go anywhere else. Seats of those who aren't in the
        /// run are left empty, so that the others keep their ids.
        /// </summary>
        public List<SavedSeat> Save(System.Func<int, bool> inRun) =>
            seats.Select((s, id) => inRun(id) ? new SavedSeat { token = s.token, name = s.name, color = s.color } : new SavedSeat()).ToList();

        /// <summary>
        /// Goes on with a saved run: everyone in it has the id they had then. Those of them who are here now are known by
        /// their tokens, and get their colour back. Everyone else here comes after them, so ids change for anyone here.
        /// </summary>
        public void Restore(IReadOnlyList<SavedSeat> saved)
        {
            var removed = banned.Select(id => seats[id]).ToList();
            var here = seats.Where(s => s.taken).ToList();
            var kept = seats.Where(s => s.taken || removed.Contains(s)).ToList();
            seats.Clear();
            for (int id = 0; id < saved.Count; id++)
            {
                bool empty = saved[id].token.Length == 0;
                seats.Add(new Seat { token = empty ? null : saved[id].token, name = empty ? PlayerNames.Default(id) : saved[id].name, color = saved[id].color });
            }

            foreach (var seat in kept)
            {
                seat.taken = false; // until it is their turn to pick a colour
                int id = seats.FindIndex(s => s.token == seat.token);
                seat.color = id == Nobody ? Nobody : seats[id].color;
                seat.name = "";
                if (id == Nobody) seats.Add(seat);
                else seats[id] = seat;
            }
            // In order of id, so those who are back come before anyone new.
            for (int id = 0; id < seats.Count; id++)
            {
                if (!kept.Contains(seats[id])) continue;
                PickName(id);
                if (!here.Contains(seats[id])) continue;
                seats[id].color = PickColor(seats[id]);
                seats[id].taken = true;
            }
            banned.Clear();
            foreach (var seat in removed) banned.Add(seats.IndexOf(seat));
        }

        /// <summary>Their own if nobody here has it, or else one that nobody here has, and best of all nobody who may come back.</summary>
        int PickColor(Seat seat)
        {
            bool Here(int color) => seats.Exists(s => s != seat && s.taken && s.color == color);
            if (seat.color != Nobody && !Here(seat.color)) return seat.color;
            var free = Enumerable.Range(0, Colors).Where(c => !Here(c)).ToList();
            foreach (int color in free) if (!seats.Exists(s => s != seat && s.color == color)) return color;
            return free.Count > 0 ? free[0] : seats.IndexOf(seat) % Colors;
        }

        /// <summary>Their seat is kept for when they come back.</summary>
        public void Leave(ulong client)
        {
            int id = PlayerOf(client);
            if (id != Nobody) seats[id].taken = false;
        }

        /// <summary>Frees the seats of clients who are gone without anyone having said so, or they would be missed for good.</summary>
        public void LeaveUnless(System.Func<ulong, bool> isHere)
        {
            foreach (var seat in seats) if (seat.taken && !isHere(seat.client)) seat.taken = false;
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
        int Resolve(ref string token, string launch)
        {
            int before = FromLaunch(token, launch);
            if (before != Nobody && !seats[before].taken) return before;
            string first = token;
            for (int copy = 2; ; copy++)
            {
                string wanted = token;
                int id = seats.FindIndex(s => s.token == wanted);
                if (id == Nobody || !seats[id].taken) return id;
                token = first + "#" + copy;
            }
        }

        /// <summary>The seat this same start of the game had, which tells two copies on one machine apart when they come back.</summary>
        int FromLaunch(string token, string launch) =>
            string.IsNullOrEmpty(launch) ? Nobody : seats.FindIndex(s => s.launch == launch && (s.token == token || s.token.StartsWith(token + "#", System.StringComparison.Ordinal)));
    }
}
