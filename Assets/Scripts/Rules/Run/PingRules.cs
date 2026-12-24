using System;
using System.Collections.Generic;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;

namespace Downhill.Rules.Run
{
    /// <summary>What a ping says. Sent as a number, so only add to the end.</summary>
    public enum PingMeaning : byte { Look, GoodLine, Avoid, Tow }

    /// <summary>What a ping is on. On a car or a player it goes where they go.</summary>
    public enum PingOn : byte { Place, Car, Player }

    /// <summary>What becomes of a ping someone wants to place.</summary>
    public enum PingAnswer { Ok, Refused, TooSoon, NothingThere, NotNow, TooFar, OffStage }

    /// <summary>One mark in the world. Plain numbers, as it is sent like this.</summary>
    public struct PingMark
    {
        /// <summary>Goes up by one for each ping, so the newest has the highest.</summary>
        public int serial;
        /// <summary>Who placed it.</summary>
        public int player;
        public PingMeaning meaning;
        public PingOn on;
        /// <summary>The player it is on, or whose car it is on.</summary>
        public int target;
        /// <summary>Where it is, in the world. For one that follows something, where that was last.</summary>
        public float x, y, z;
    }

    /// <summary>What pings may be. Used by the host to decide, and by whoever asks to see why not. Placeholder numbers.</summary>
    public static class PingRules
    {
        public const int MostEach = 3;
        /// <summary>Seconds one lasts, and seconds between two of one player's.</summary>
        public const float Lasts = 60f, Apart = 0.5f;
        /// <summary>How far a player can point, and how far off the host lets it be, as they may have moved since. Metres.</summary>
        public const float Reach = 300f, MostDistance = 350f;
        /// <summary>No stop to go to: no pings.</summary>
        public const int Nowhere = -1;

        /// <summary>Made of values that exist. Anything can come in over the network.</summary>
        public static bool IsValid(in PingMark p) =>
            p.meaning <= PingMeaning.Tow && p.on <= PingOn.Player && IsNumber(p.x) && IsNumber(p.y) && IsNumber(p.z)
            && (p.on == PingOn.Place || p.target >= 0 && !(p.on == PingOn.Player && p.target == p.player)); // nobody needs showing where they are themselves

        static bool IsNumber(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>The stop at the end of the current stage. In a camp that is the next one, so a line can be pointed out before setting off.</summary>
        public static int StopAhead(RunState s)
        {
            int stop = s.phase == RunPhase.Driving ? s.stop : s.phase == RunPhase.AtCamp ? s.stop + 1 : Nowhere;
            return stop <= EconomyConfig.StagesPerMountain ? stop : Nowhere;
        }

        /// <summary>On the stage that ends at this stop, camps at both ends included.</summary>
        public static bool IsOnStage(MountainLayout layout, int stop, MapPoint p) =>
            stop >= 1 && stop < layout.Camps.Length && p.X >= 0 && p.X <= layout.TotalWidth
            && p.Z >= layout.Camps[stop - 1].StartZ && p.Z <= layout.Camps[stop].EndZ;

        public static string Words(PingMeaning meaning)
        {
            switch (meaning)
            {
                case PingMeaning.Look: return "Look here";
                case PingMeaning.GoodLine: return "Good line";
                case PingMeaning.Avoid: return "Avoid";
                case PingMeaning.Tow: return "Need a tow";
                default: throw new ArgumentOutOfRangeException(nameof(meaning));
            }
        }

        /// <summary>Why there is no ping, for whoever asked, or null if there is nothing to say.</summary>
        public static string Words(PingAnswer answer)
        {
            switch (answer)
            {
                case PingAnswer.NothingThere: return "Nothing there to mark";
                case PingAnswer.NotNow: return "Pings only work on the mountain";
                case PingAnswer.TooFar: return "That is too far away to mark";
                case PingAnswer.OffStage: return "That isn't on this stage";
                default: return null;
            }
        }
    }

    /// <summary>
    /// Every ping there is. The host has the only one and sends what is on it. A ping goes when its time is up, when it is the
    /// oldest of too many, when whoever placed it leaves, and with the stage and the run.
    /// </summary>
    public sealed class PingBoard
    {
        struct Kept { public PingMark ping; public ulong connection; public double until; }

        const int Whole = 5, Parts = 3; // numbers sent for each ping

        readonly List<Kept> kept = new List<Kept>(); // oldest first
        readonly Dictionary<int, double> last = new Dictionary<int, double>(); // when each player placed one
        TeamRun run;
        int stop = PingRules.Nowhere, mountain, serial;

        /// <summary>Goes up when there is something to send. A followed car moving isn't, as everyone can see where it is.</summary>
        public int Version { get; private set; }
        public int Count => kept.Count;

        /// <summary>Where something that is followed is now, or false once it is gone.</summary>
        public delegate bool Finder(PingOn on, int target, out float x, out float y, out float z);

        public void Clear()
        {
            if (kept.Count > 0) Version++;
            kept.Clear();
            last.Clear();
        }

        /// <summary>Takes away what is over. Call it often, and before adding.</summary>
        /// <param name="playerOf">The player on a connection, or Nobody once it is closed.</param>
        public void Follow(TeamRun now, Func<ulong, int> playerOf, Finder find, double time)
        {
            int ahead = now == null ? PingRules.Nowhere : PingRules.StopAhead(now.state), on = now == null ? 0 : now.state.mountain;
            if (now != run || ahead != stop || on != mountain) Clear();
            (run, stop, mountain) = (now, ahead, on);
            for (int i = kept.Count - 1; i >= 0; i--)
            {
                var k = kept[i];
                if (time >= k.until || playerOf(k.connection) != k.ping.player)
                {
                    kept.RemoveAt(i);
                    Version++;
                    continue;
                }
                if (k.ping.on == PingOn.Place) continue;
                if (find(k.ping.on, k.ping.target, out float x, out float y, out float z)) (k.ping.x, k.ping.y, k.ping.z) = (x, y, z);
                else
                {
                    k.ping.on = PingOn.Place; // it stays where they were last
                    k.ping.target = 0;
                    Version++;
                }
                kept[i] = k;
            }
        }

        /// <summary>Adds one that has been checked for place and distance. This checks the rest.</summary>
        public PingAnswer TryAdd(PingMark ping, ulong connection, double time)
        {
            if (!PingRules.IsValid(ping) || ping.player < 0) return PingAnswer.Refused;
            if (stop == PingRules.Nowhere) return PingAnswer.NotNow;
            if (last.TryGetValue(ping.player, out double before) && time - before < PingRules.Apart) return PingAnswer.TooSoon;
            last[ping.player] = time;
            int theirs = 0;
            foreach (var k in kept) if (k.ping.player == ping.player) theirs++;
            if (theirs >= PingRules.MostEach) kept.RemoveAt(kept.FindIndex(k => k.ping.player == ping.player));
            ping.serial = ++serial;
            if (ping.on == PingOn.Place) ping.target = 0;
            kept.Add(new Kept { ping = ping, connection = connection, until = time + PingRules.Lasts });
            Version++;
            return PingAnswer.Ok;
        }

        /// <summary>All of them as plain numbers.</summary>
        public void Write(out int[] whole, out float[] parts)
        {
            whole = new int[kept.Count * Whole];
            parts = new float[kept.Count * Parts];
            for (int i = 0; i < kept.Count; i++)
            {
                var p = kept[i].ping;
                new[] { p.serial, p.player, (int)p.meaning, (int)p.on, p.target }.CopyTo(whole, i * Whole);
                new[] { p.x, p.y, p.z }.CopyTo(parts, i * Parts);
            }
        }

        /// <summary>The other way round. Leaves out whatever makes no sense.</summary>
        public static List<PingMark> Read(int[] whole, float[] parts)
        {
            var pings = new List<PingMark>();
            int count = whole == null || parts == null ? 0 : Math.Min(whole.Length / Whole, parts.Length / Parts);
            for (int i = 0; i < count; i++)
            {
                int w = i * Whole, f = i * Parts;
                if (whole[w + 2] < 0 || whole[w + 2] > (int)PingMeaning.Tow || whole[w + 3] < 0 || whole[w + 3] > (int)PingOn.Player) continue;
                var p = new PingMark
                {
                    serial = whole[w], player = whole[w + 1], meaning = (PingMeaning)whole[w + 2], on = (PingOn)whole[w + 3], target = whole[w + 4],
                    x = parts[f], y = parts[f + 1], z = parts[f + 2],
                };
                if (PingRules.IsValid(p)) pings.Add(p);
            }
            return pings;
        }
    }
}
