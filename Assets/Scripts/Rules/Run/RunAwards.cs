using System;
using System.Collections.Generic;
using System.Linq;

namespace Downhill.Rules.Run
{
    /// <summary>What one player has done over a whole run. TeamRun keeps count.</summary>
    [Serializable]
    public class PlayerTally
    {
        /// <summary>Dollars of cargo, on mountains that are over.</summary>
        public int delivered;
        /// <summary>Dollars spent on teammates' repairs and on the quota.</summary>
        public int helped;
        public int wrecks;
        /// <summary>Stops they reached before anyone else.</summary>
        public int firstIn;
        /// <summary>Stops they reached without their car.</summary>
        public int walkedIn;
    }

    public enum AwardKind { MostValuableDriver, WorstDriver, LeadFoot, Hiker, SoftTouch }

    public sealed class Award
    {
        public AwardKind kind;
        /// <summary>More than one if they tied.</summary>
        public List<int> playerIds;
        /// <summary>What they won it with: dollars or a count, depending on the award.</summary>
        public int amount;
    }

    /// <summary>The awards at the end of a run. An award nobody did anything for isn't given.</summary>
    public static class RunAwards
    {
        public static List<Award> For(TeamRun run)
        {
            var awards = new List<Award>();
            Give(awards, run, AwardKind.MostValuableDriver, t => t.delivered);
            Give(awards, run, AwardKind.WorstDriver, t => t.wrecks);
            Give(awards, run, AwardKind.LeadFoot, t => t.firstIn);
            Give(awards, run, AwardKind.Hiker, t => t.walkedIn);
            Give(awards, run, AwardKind.SoftTouch, t => t.helped);
            return awards;
        }

        static void Give(List<Award> awards, TeamRun run, AwardKind kind, Func<PlayerTally, int> score)
        {
            int best = run.tallies.Count == 0 ? 0 : run.tallies.Values.Max(score);
            if (best <= 0) return;
            awards.Add(new Award { kind = kind, amount = best, playerIds = run.tallies.Where(t => score(t.Value) == best).Select(t => t.Key).OrderBy(id => id).ToList() });
        }
    }
}
