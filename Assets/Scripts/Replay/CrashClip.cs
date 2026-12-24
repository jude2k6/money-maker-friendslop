using System;
using System.Collections.Generic;
using Downhill.Settings;
using System.Numerics;

namespace Downhill.Replay
{
    /// <summary>What to record of a crash, what makes one good, and how to show it. ALL PLACEHOLDERS, never playtested.</summary>
    public sealed class ReplayConfig
    {
        public int samplesPerSecond = 15;
        /// <summary>Seconds kept from before and after the hardest hit.</summary>
        public float before = 2.5f, after = 3f;
        /// <summary>A change in speed this big, m/s, makes it a crash worth keeping.</summary>
        public float leastHit = 6f;
        /// <summary>Only what is this near the crash, metres, is in it.</summary>
        public float nearby = 60f;
        /// <summary>The most cars and loose parts that are recorded at once. The wreck can be towed, so it counts as a car.</summary>
        public int cars = 5, parts = 8;
        /// <summary>Faster than this, m/s, something was put elsewhere and didn't drive there.</summary>
        public float teleport = 90f;

        // Points. A hit scores its change in speed, up to mostHit.
        public float mostHit = 25f, perWheel = 6f, perDoor = 3f, perMod = 5f, perRoll = 6f, perSecondInAir = 4f, perOtherCar = 8f;

        // Showing it: this slow, from just before the hit until a little after.
        public float slow = 0.3f, slowBefore = 0.3f, slowAfter = 0.9f;
    }

    public struct ReplayPose
    {
        public Vector3 at;
        public Quaternion turn;

        public static ReplayPose Between(in ReplayPose a, in ReplayPose b, float t) =>
            new ReplayPose { at = Vector3.Lerp(a.at, b.at, t), turn = Quaternion.Slerp(a.turn, b.turn, t) };
    }

    /// <summary>Something that moves in a clip. It is only there for a run of frames without gaps.</summary>
    public abstract class ReplayActor
    {
        /// <summary>The clip's frame that poses[0] is from.</summary>
        public int first;
        /// <summary>In metres from the clip's origin.</summary>
        public ReplayPose[] poses = new ReplayPose[0];

        public int Last => first + poses.Length - 1;

        /// <summary>Where it is at a frame, which can be between two. False when it isn't there.</summary>
        public bool TryPose(float frame, out ReplayPose pose)
        {
            pose = default;
            float i = frame - first;
            if (!(i >= 0f) || i > poses.Length - 1) return false;
            int from = Math.Min((int)i, Math.Max(0, poses.Length - 2)), to = Math.Min(from + 1, poses.Length - 1);
            pose = ReplayPose.Between(poses[from], poses[to], i - from);
            return true;
        }
    }

    public sealed class ReplayCar : ReplayActor
    {
        /// <summary>What a car's state byte holds: the low four bits are the wheels that have gone.</summary>
        public const byte Driven = 16, InAir = 32, Rebuilt = 64;

        /// <summary>Whose car it is, or -1 for the wreck.</summary>
        public int player = -1;
        /// <summary>PaintJob, PlayerLook of whoever drives it, and their colours as 0xRRGGBB.</summary>
        public ulong paint, look;
        public int color, driverColor;
        /// <summary>CarBuild, and what it was after the crash broke something off.</summary>
        public uint build, buildAfter;
        /// <summary>The hardest hit it took, m/s. 0 for a bystander.</summary>
        public float hit;
        /// <summary>CarPanels that are loose and not held shut, and those torn off, for each frame.</summary>
        public byte[] loose = new byte[0], torn = new byte[0];
        public byte[] state = new byte[0];

        public uint BuildAt(int i) => (state[i] & Rebuilt) != 0 ? buildAfter : build;
    }

    public sealed class ReplayPart : ReplayActor
    {
        /// <summary>A kind no PartKind has: a rockslide's rock. Its index is which of the mountain's, and its car means nothing.</summary>
        public const byte Rock = 255;

        /// <summary>PartKind, and which one.</summary>
        public byte kind, index;
        /// <summary>The car in the clip it came off.</summary>
        public int car;
    }

    /// <summary>The logging truck. The trail and its station on it say where all of it is.</summary>
    public sealed class ReplayTruck
    {
        /// <summary>The clip's frame that stations[0] is from.</summary>
        public int first;
        public float[] stations = new float[0];

        /// <summary>False when it isn't there at this frame, which can be between two.</summary>
        public bool TryStation(float frame, out float station)
        {
            station = 0f;
            float i = frame - first;
            if (!(i >= 0f) || i > stations.Length - 1) return false;
            int from = (int)i, to = Math.Min(from + 1, stations.Length - 1);
            station = stations[from] + (stations[to] - stations[from]) * (i - from);
            return true;
        }
    }

    /// <summary>A crash, ready to be sent and shown. It is in the mountain's own space, and has the seed to build it from.</summary>
    public sealed class CrashClip
    {
        public ulong seed;
        /// <summary>1 is the run's first.</summary>
        public int mountain;
        public Vector3 origin;
        public int samplesPerSecond, frames;
        /// <summary>The frame of the hardest hit, and the car that took it.</summary>
        public int hitFrame, hitCar;
        /// <summary>How fast it was going, m/s.</summary>
        public float speed;
        public float score;
        public ReplayCar[] cars = new ReplayCar[0];
        public ReplayPart[] parts = new ReplayPart[0];
        /// <summary>Null if it wasn't near.</summary>
        public ReplayTruck truck;

        public ReplayCar Star => cars[hitCar];
        public float Seconds => (frames - 1) / (float)samplesPerSecond;
        public float HitSecond => hitFrame / (float)samplesPerSecond;
    }

    /// <summary>What a clip has in it, for the score and the caption.</summary>
    public struct CrashFacts
    {
        public int wheels, doors, mods, rolls, otherCars;
        public float hit, inAir;

        public static CrashFacts Of(CrashClip clip)
        {
            var f = new CrashFacts { hit = clip.Star.hit };
            foreach (var car in clip.cars)
            {
                if (car.hit <= 0f) continue; // a car driving past has no part in it
                if (car != clip.Star) f.otherCars++;
                int last = car.poses.Length - 1;
                f.wheels += Added(car.state[0], car.state[last], 0xF);
                f.doors += Added(car.torn[0], car.torn[last], 0xFF);
                if ((car.state[last] & ReplayCar.Rebuilt) != 0) f.mods += Added(car.buildAfter, car.build, ~0u);
                if (car != clip.Star) continue;
                for (int i = 0; i <= last; i++) if ((car.state[i] & ReplayCar.InAir) != 0) f.inAir += 1f / clip.samplesPerSecond;
                f.rolls = Rolls(car.poses);
            }
            return f;
        }

        static int Added(uint before, uint after, uint of)
        {
            int count = 0;
            for (uint bits = after & ~before & of; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        /// <summary>How many times it ended up on its roof, coming from its wheels.</summary>
        static int Rolls(ReplayPose[] poses)
        {
            int rolls = 0;
            bool over = true; // starting on its roof doesn't count
            foreach (var pose in poses)
            {
                float up = Vector3.Transform(Vector3.UnitY, pose.turn).Y;
                if (up > 0.5f) over = false;
                else if (up < -0.5f && !over) { over = true; rolls++; }
            }
            return rolls;
        }

        /// <summary>In words, such as "72 km/h, 2 wheels lost, rolled over".</summary>
        public string Describe(float speed, bool mph = false)
        {
            var words = new List<string> { SettingsRules.Speed(speed, mph) };
            void Say(int count, string one, string more) { if (count > 0) words.Add(count == 1 ? one : $"{count} {more}"); }
            Say(wheels, "a wheel lost", "wheels lost");
            Say(doors, "a door torn off", "doors torn off");
            Say(mods, "a mod broken off", "mods broken off");
            if (rolls > 0) words.Add(rolls == 1 ? "rolled over" : $"rolled {rolls} times");
            Say(otherCars, "another car hit", "other cars hit");
            return string.Join(", ", words);
        }

        public float Score(ReplayConfig c) =>
            Math.Min(hit, c.mostHit) + wheels * c.perWheel + doors * c.perDoor + mods * c.perMod + rolls * c.perRoll + inAir * c.perSecondInAir + otherCars * c.perOtherCar;
    }
}
