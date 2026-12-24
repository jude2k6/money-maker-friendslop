using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;

namespace Downhill.CameraRig
{
    /// <summary>Who may watch whom while waiting for the others to reach a stop. Free of Unity, so it is tested.</summary>
    public static class WatchRules
    {
        /// <summary>Moved further than this from where they started watching, metres, they are no longer just waiting. A car rocks a little on its springs.</summary>
        public const float Strayed = 0.5f;

        /// <summary>Someone who has reached the stop may watch anyone still on the way there.</summary>
        public static bool CanWatch(RunState s, int me, int other)
        {
            if (s == null || s.phase != RunPhase.Driving || me == other) return false;
            RunPlayer mine = s.FindPlayer(me), theirs = s.FindPlayer(other);
            return mine != null && mine.connected && mine.arrived && theirs != null && theirs.connected && !theirs.arrived;
        }

        /// <summary>Everyone there is to watch, in order of player id.</summary>
        public static List<int> Watchable(RunState s, int me) =>
            s == null ? new List<int>() : s.players.Select(p => p.id).Where(id => CanWatch(s, me, id)).OrderBy(id => id).ToList();

        /// <summary>The controls for getting about are being used. The same threshold as for walking off out of an emote.</summary>
        public static bool Moves(float right, float forward, bool jump, bool use) => right * right + forward * forward > 0.04f || jump || use;
    }
}
