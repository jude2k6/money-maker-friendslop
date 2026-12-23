using System;
using System.Collections.Generic;

namespace Downhill.World
{
    /// <summary>Where one animal or rock is.</summary>
    public struct LifeEntry
    {
        public const byte Panicking = 1, Dazed = 2, Trembling = 4;

        public ushort id;
        public float x, y, z;  // in the mountain's space
        public float yaw;      // degrees
        public byte state;
    }

    /// <summary>What the host tells clients about everything moving on the mountain, some of it at a time.</summary>
    public sealed class LifeNews
    {
        /// <summary>Which mountain it is about. News of the last one can arrive after the next is built.</summary>
        public ushort mountain;
        /// <summary>Goes up with each send. Late news is thrown away.</summary>
        public ushort sequence;
        public bool truck, horn;
        public double truckStation;
        public float truckSpeed;
        public readonly List<LifeEntry> entries = new List<LifeEntry>();
    }

    /// <summary>
    /// Packs the news into bytes: positions to a centimetre, 12 bytes for each animal or rock. Plain C#, so it is tested.
    /// </summary>
    public static class LifeCodec
    {
        const int Header = 5, Truck = 4, Entry = 12;
        /// <summary>Entries in one packet, which keeps it well inside what an unreliable message can carry.</summary>
        public const int MostEntries = 80;
        const float Below = 500f; // heights are sent from here up, as ravines can go under 0

        /// <summary>Packs up to MostEntries of the entries, starting at this one.</summary>
        public static byte[] Pack(LifeNews news, int from = 0)
        {
            int count = Math.Max(0, Math.Min(MostEntries, news.entries.Count - from));
            var data = new byte[Header + (news.truck ? Truck : 0) + count * Entry];
            int at = 0;
            Put(data, ref at, news.mountain, 2);
            Put(data, ref at, news.sequence, 2);
            Put(data, ref at, (news.truck ? 1 : 0) | (news.horn ? 2 : 0), 1);
            if (news.truck)
            {
                Put(data, ref at, Centimetres(news.truckStation, 0xFFFFFF), 3);
                Put(data, ref at, (int)Math.Max(0, Math.Min(255, news.truckSpeed * 10 + 0.5)), 1);
            }
            for (int i = from; i < from + count; i++)
            {
                var e = news.entries[i];
                Put(data, ref at, e.id, 2);
                Put(data, ref at, Centimetres(e.x, 0xFFFF), 2);
                Put(data, ref at, Centimetres(e.y + Below, 0xFFFFFF), 3);
                Put(data, ref at, Centimetres(e.z, 0xFFFFFF), 3);
                Put(data, ref at, (int)Math.Round(e.yaw / 360.0 * 256) & 255, 1);
                Put(data, ref at, e.state, 1);
            }
            return data;
        }

        /// <summary>False, leaving the news in any state, if it isn't something Pack made.</summary>
        public static bool TryUnpack(byte[] data, LifeNews news)
        {
            news.entries.Clear();
            if (data == null || data.Length < Header) return false;
            int at = 0;
            news.mountain = (ushort)Take(data, ref at, 2);
            news.sequence = (ushort)Take(data, ref at, 2);
            int flags = Take(data, ref at, 1);
            news.truck = (flags & 1) != 0;
            news.horn = (flags & 2) != 0;
            int rest = data.Length - Header - (news.truck ? Truck : 0);
            if (rest < 0 || rest % Entry != 0 || rest / Entry > MostEntries) return false;
            if (news.truck)
            {
                news.truckStation = Take(data, ref at, 3) / 100.0;
                news.truckSpeed = Take(data, ref at, 1) / 10f;
            }
            while (at < data.Length)
            {
                var e = new LifeEntry { id = (ushort)Take(data, ref at, 2) };
                e.x = Take(data, ref at, 2) / 100f;
                e.y = Take(data, ref at, 3) / 100f - Below;
                e.z = Take(data, ref at, 3) / 100f;
                e.yaw = Take(data, ref at, 1) * 360f / 256f;
                e.state = (byte)Take(data, ref at, 1);
                news.entries.Add(e);
            }
            return true;
        }

        static int Centimetres(double metres, int most) => (int)Math.Max(0, Math.Min(most, Math.Round(metres * 100)));

        static void Put(byte[] data, ref int at, int value, int bytes)
        {
            for (int i = 0; i < bytes; i++) data[at++] = (byte)(value >> (8 * i));
        }

        static int Take(byte[] data, ref int at, int bytes)
        {
            int value = 0;
            for (int i = 0; i < bytes; i++) value |= data[at++] << (8 * i);
            return value;
        }
    }

    /// <summary>
    /// Smooths one thing's movement on a client: it glides to each new place in the time it took the news to come, so
    /// it runs one send behind.
    /// </summary>
    public struct LifeTrack
    {
        const float Jump = 15f; // further than this at once is a new start, not a move

        public float x, y, z, yaw;
        /// <summary>When news of it last came.</summary>
        public float heard;
        float fromX, fromY, fromZ, fromYaw, toX, toY, toZ, turn, taken, lasts;
        bool started;

        public void Hear(in LifeEntry e, float now)
        {
            float dx = e.x - x, dy = e.y - y, dz = e.z - z;
            if (!started || dx * dx + dy * dy + dz * dz > Jump * Jump) { x = e.x; y = e.y; z = e.z; yaw = e.yaw; }
            fromX = x; fromY = y; fromZ = z; fromYaw = yaw;
            toX = e.x; toY = e.y; toZ = e.z;
            turn = e.yaw - yaw;
            turn -= 360f * (float)Math.Floor((turn + 180f) / 360f);
            // After a long silence it has only just set off, so don't take that long again.
            lasts = started ? Math.Max(0.05f, Math.Min(0.25f, now - heard)) : 0.1f;
            taken = 0f;
            heard = now;
            started = true;
        }

        public void Step(float dt)
        {
            taken += dt;
            float t = lasts > 0f ? Math.Min(1f, taken / lasts) : 1f;
            x = fromX + (toX - fromX) * t;
            y = fromY + (toY - fromY) * t;
            z = fromZ + (toZ - fromZ) * t;
            yaw = fromYaw + turn * t;
        }
    }
}
