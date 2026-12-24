using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;

namespace Downhill.Rules.Run
{
    /// <summary>One player's own totals over every run they have been in. They unlock nothing.</summary>
    public sealed class CareerTotals
    {
        /// <summary>Mountains whose quota was met with this player in the payday.</summary>
        public long mountains;
        public long seasons;
        /// <summary>The most mountains got through in one run of Endless.</summary>
        public long endless;
        /// <summary>Payday shares and stunt bonuses.</summary>
        public long dollars;
        public long bestPayday;
        public long items, cargoValue;
        public long stunts, wrecks;
        /// <summary>The most value one piece of cargo lost in their hands on one mountain, from the report.</summary>
        public long worstCrash;

        /// <summary>For the page that shows them.</summary>
        public IEnumerable<(string what, string amount)> Lines()
        {
            yield return ("Mountains finished", $"{mountains}");
            yield return ("Seasons won", $"{seasons}");
            yield return ("Furthest in Endless, mountains", $"{endless}");
            yield return ("Dollars earned", $"${dollars}");
            yield return ("Best payday", $"${bestPayday}");
            yield return ("Cargo delivered", items == 1 ? "1 item" : $"{items} items");
            yield return ("Worth of cargo delivered", $"${cargoValue}");
            yield return ("Stunts paid for", $"{stunts}");
            yield return ("Cars wrecked", $"{wrecks}");
            yield return ("Worst crash: value lost on one item", $"${worstCrash}");
        }
    }

    /// <summary>What one mountain adds, once it has ended one way or another.</summary>
    public sealed class CareerMountain
    {
        /// <summary>With the run's seed, this tells one mountain from another, however often it is played.</summary>
        public ulong seed;
        public int mountain;
        public RunMode mode;
        public bool finished, wonSeason;
        public int pay, stuntPay, stunts, items, cargoValue, wrecks;
    }

    /// <summary>The totals, and which mountains are in them.</summary>
    public sealed class CareerBook
    {
        /// <summary>How many mountains are remembered. The oldest are forgotten, long after anyone could load them again.</summary>
        public const int Remembered = 2000;

        public readonly CareerTotals totals = new CareerTotals();
        /// <summary>Oldest first.</summary>
        public readonly List<(ulong seed, int mountain, bool finished)> counted = new List<(ulong, int, bool)>();

        /// <summary>
        /// A mountain counts once. Going on with a saved run can play one again, which then adds nothing. The one
        /// exception: after failing it, finishing it still counts, which only the mountain of the day allows.
        /// </summary>
        /// <returns>True if it was added.</returns>
        public bool Add(CareerMountain m)
        {
            int at = counted.FindIndex(c => c.seed == m.seed && c.mountain == m.mountain);
            if (at >= 0 && (counted[at].finished || !m.finished)) return false;
            if (at >= 0) counted.RemoveAt(at);
            counted.Add((m.seed, m.mountain, m.finished));
            if (counted.Count > Remembered) counted.RemoveRange(0, counted.Count - Remembered);

            var t = totals;
            if (m.finished) t.mountains = Sum(t.mountains, 1);
            if (m.wonSeason) t.seasons = Sum(t.seasons, 1);
            if (m.finished && m.mode == RunMode.Endless) t.endless = Math.Max(t.endless, m.mountain + 1L);
            t.dollars = Sum(t.dollars, Sum(m.pay, m.stuntPay));
            t.bestPayday = Math.Max(t.bestPayday, m.pay);
            t.items = Sum(t.items, m.items);
            t.cargoValue = Sum(t.cargoValue, m.cargoValue);
            t.stunts = Sum(t.stunts, m.stunts);
            t.wrecks = Sum(t.wrecks, m.wrecks);
            return true;
        }

        static long Sum(long a, long b) => a > long.MaxValue - b ? long.MaxValue : a + b;
    }

    /// <summary>
    /// Watches the run as one player's machine sees it, and says when a mountain has ended for them. Only what this
    /// machine saw counts: someone who has left before the payout gets nothing from that mountain, unless they are back
    /// while the crew is still at the garage, where the payday can still be read.
    /// </summary>
    public sealed class CareerWatch
    {
        ulong seed;
        int mountain = -1;
        int stuntPay, stunts, wrecks;
        Ride? ride;
        (ulong, int)? told;

        /// <summary>This player has just been paid for a stunt.</summary>
        public void Stunt(int dollars)
        {
            stuntPay += Math.Max(0, dollars);
            stunts++;
        }

        /// <summary>Look whenever the run has changed.</summary>
        /// <returns>What to add, the first time a mountain is seen to have ended. Otherwise null.</returns>
        public CareerMountain Look(TeamRun run, int me)
        {
            var player = run?.state.FindPlayer(me);
            if (player == null || !player.connected) return null;
            var s = run.state;
            bool allWrecked = s.phase == RunPhase.Fired && s.firedReason == FiredReason.AllCarsTotalled;
            // Which mountain this news is about. The garage counts as the next one already.
            int about = s.phase == RunPhase.Garage ? s.mountain - 1 : s.mountain;
            if (s.seed != seed || about != mountain)
            {
                (seed, mountain) = (s.seed, about);
                Clear();
            }

            if ((s.phase == RunPhase.Driving || allWrecked) && ride is Ride had && had != Ride.OnFoot && player.ride == Ride.OnFoot && !player.newcomer) wrecks++;
            ride = player.ride;

            if (s.phase != RunPhase.Garage && !s.IsOver) return null;
            if (about < 0 || told == (s.seed, about)) return null;
            var mine = allWrecked ? null : run.lastSettlement?.pay.Find(p => p.playerId == me);
            // No payday for them: they joined after it, or left before it without having delivered anything.
            if (!allWrecked && mine == null) return null;

            bool met = !allWrecked && run.lastSettlement.quotaMet;
            var delivered = s.ledger.deliveries.Where(d => d.playerId == me).ToList();
            var result = new CareerMountain
            {
                seed = s.seed, mountain = about, mode = s.mode, finished = met, wonSeason = s.phase == RunPhase.Won && s.mode == RunMode.Season,
                pay = met ? mine.paid : 0, stuntPay = stuntPay, stunts = stunts, wrecks = wrecks,
                items = delivered.Count, cargoValue = delivered.Sum(d => d.amount),
            };
            told = (s.seed, about);
            Clear();
            return result;
        }

        void Clear()
        {
            stuntPay = stunts = wrecks = 0;
            ride = null;
        }

        /// <summary>The most this player lost on one piece of cargo in a mountain's report.</summary>
        public static int WorstCrash(IncidentReport report, int me) => report == null ? 0 : report.incidents
            .Where(i => i.kind != IncidentKind.Wreck && (i.holder == me || i.partner == me))
            .Select(i => i.dollars).DefaultIfEmpty(0).Max();
    }
}
