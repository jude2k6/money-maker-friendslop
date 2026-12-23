using System;
using Downhill.Rules.Mountain;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// The mountain of the day: one seed for each date in UTC, worked out here alike on every machine, with no
    /// server. A day is a number, yyyymmdd, so that no calendar or language settings come into it.
    /// </summary>
    public static class DailyMountain
    {
        /// <summary>Which mountain of a run it is, which sets how steep. Placeholder.</summary>
        public const int Number = 1; // TeamRun starts at its first mountain, so anything else needs that changed too
        const ulong Salt = 0x4441494C594D544EUL; // keeps the day's number clear of seeds used elsewhere

        /// <param name="utc">A time in UTC.</param>
        public static int DateOf(DateTime utc) => utc.Year * 10000 + utc.Month * 100 + utc.Day;

        public static ulong Seed(int date) => new SeededRandom(Salt ^ (ulong)date).NextULong();

        public static MountainModifiers Modifiers(int date) => MountainGenerator.ModifiersFor(Seed(date), Number);

        /// <summary>Such as 2026-12-23.</summary>
        public static string Name(int date) => $"{date / 10000:0000}-{date / 100 % 100:00}-{date % 100:00}";
    }

    /// <summary>
    /// The best this player's crews have done: on the latest day they played, and on any day. Kept as a line of
    /// text on their own machine.
    /// </summary>
    public sealed class DailyBest
    {
        int day, onDay;

        /// <summary>The most ever taken, and the day it was, or 0 and 0.</summary>
        public int Best { get; private set; }
        public int BestDay { get; private set; }

        /// <summary>The most taken on this day, or 0.</summary>
        public int On(int date) => date == day ? onDay : 0;

        /// <summary>Records a finished mountain. True if it beat the best for that day.</summary>
        public bool Offer(int date, int takings)
        {
            if (date <= 0 || takings <= On(date)) return false;
            // An older day, from a host whose clock is behind, doesn't push out a newer one.
            if (date >= day) (day, onDay) = (date, takings);
            if (takings > Best) (Best, BestDay) = (takings, date);
            return true;
        }

        public string Write() => $"{day},{onDay},{BestDay},{Best}";

        /// <summary>Anything that can't be read is no record.</summary>
        public static DailyBest Read(string text)
        {
            var record = new DailyBest();
            var parts = (text ?? "").Split(',');
            if (parts.Length == 4 && int.TryParse(parts[0], out int d) && int.TryParse(parts[1], out int on)
                && int.TryParse(parts[2], out int bestDay) && int.TryParse(parts[3], out int best))
                (record.day, record.onDay, record.BestDay, record.Best) = (d, on, bestDay, best);
            return record;
        }
    }
}
