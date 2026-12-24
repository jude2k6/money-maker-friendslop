using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// Who has said they are ready to set off, from a camp, the start line or the garage. Lives on the host. It only
    /// informs: the host sets off whenever they like, so nobody can hold the crew up. Everyone starts as not ready
    /// at each stop. It goes by connection as well as player, so someone who leaves is no longer ready, even if they are
    /// straight back.
    /// </summary>
    public sealed class ReadyCheck
    {
        /// <summary>There is nowhere to set off from.</summary>
        public const int Nowhere = -1;
        const int StopsApart = 8, Garage = 7;

        readonly Dictionary<int, ulong> ready = new Dictionary<int, ulong>(); // the connection each player said it from
        TeamRun run;
        int place = Nowhere;

        /// <summary>The players who are ready, in order, and the place that is about.</summary>
        public int[] Ready => ready.Keys.OrderBy(id => id).ToArray();
        public int Place => place;

        /// <summary>A number for where the crew sets off from next. It is the same for whoever gets to a camp first and once all are in.</summary>
        public static int PlaceOf(RunState s)
        {
            if (s.phase == RunPhase.Garage) return s.mountain * StopsApart + Garage;
            bool camp = s.phase == RunPhase.AtCamp || s.phase == RunPhase.Driving && !s.AtFinalStop;
            return camp ? s.mountain * StopsApart + s.stop : Nowhere;
        }

        /// <summary>There is somebody else to tell. Someone alone is never asked.</summary>
        public static bool IsAsked(RunState s) => PlaceOf(s) != Nowhere && s.players.Count(p => p.connected) > 1;

        /// <summary>This player is there, so they can say so.</summary>
        public static bool CanSay(RunState s, int player)
        {
            var them = s.FindPlayer(player);
            return PlaceOf(s) != Nowhere && them != null && them.connected && them.arrived;
        }

        /// <summary>Forgets everyone if the run has moved on, and otherwise whoever has gone. Call it often. True if anything changed.</summary>
        /// <param name="playerOf">The player on a connection, or Nobody once it is closed.</param>
        public bool Follow(TeamRun now, Func<ulong, int> playerOf)
        {
            int at = now == null ? Nowhere : PlaceOf(now.state);
            if (now != run || at != place)
            {
                ready.Clear();
                (run, place) = (now, at);
                return true;
            }
            var gone = ready.Where(p => playerOf(p.Value) != p.Key || !CanSay(now.state, p.Key)).Select(p => p.Key).ToList();
            foreach (int id in gone) ready.Remove(id);
            return gone.Count > 0;
        }

        /// <summary>A player says they are ready, or not after all. Call Follow first.</summary>
        /// <param name="about">The place they saw when they said it. The crew may have set off since.</param>
        public bool Say(int player, ulong connection, bool isReady, int about)
        {
            if (run == null || about != place || !CanSay(run.state, player)) return false;
            if (!isReady) return ready.Remove(player);
            bool news = !ready.ContainsKey(player);
            ready[player] = connection;
            return news;
        }

        /// <summary>Players who are there and haven't said they are ready.</summary>
        public static List<int> NotYet(RunState s, Func<int, bool> isReady) =>
            s.players.Where(p => CanSay(s, p.id) && !isReady(p.id)).Select(p => p.id).ToList();
    }
}
