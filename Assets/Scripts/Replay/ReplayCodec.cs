using System;
using System.IO;
using System.Numerics;

namespace Downhill.Replay
{
    /// <summary>
    /// Packs a clip into bytes to send: 13 for a car in a frame, 10 for a loose part or rock, and 4 for the truck. Positions are to the centimetre
    /// and turns to about a tenth of a degree. Reading refuses anything that doesn't add up instead of trusting it.
    /// </summary>
    public static class ReplayCodec
    {
        /// <summary>Furthest from the clip's origin that fits, metres.</summary>
        public const float Reach = 320f;
        const byte Version = 2;
        const int MostActors = 32, MostFrames = 600;

        public static byte[] Write(CrashClip clip)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(Version);
            w.Write(clip.seed);
            w.Write(clip.mountain);
            w.Write(clip.origin.X); w.Write(clip.origin.Y); w.Write(clip.origin.Z);
            w.Write((byte)clip.samplesPerSecond);
            w.Write((ushort)clip.frames);
            w.Write((ushort)clip.hitFrame);
            w.Write((byte)clip.hitCar);
            w.Write(clip.speed);
            w.Write(clip.score);
            w.Write((byte)clip.cars.Length);
            w.Write((byte)clip.parts.Length);
            foreach (var car in clip.cars)
            {
                w.Write((sbyte)car.player);
                w.Write(car.paint); w.Write(car.look);
                w.Write(car.color); w.Write(car.driverColor);
                w.Write(car.build); w.Write(car.buildAfter);
                w.Write(car.hit);
                WritePoses(w, car);
                w.Write(car.loose); w.Write(car.torn); w.Write(car.state);
            }
            foreach (var part in clip.parts)
            {
                w.Write(part.kind); w.Write(part.index); w.Write((byte)part.car);
                WritePoses(w, part);
            }
            w.Write((ushort)(clip.truck != null ? clip.truck.stations.Length : 0));
            if (clip.truck != null)
            {
                w.Write((ushort)clip.truck.first);
                foreach (float station in clip.truck.stations) w.Write(station);
            }
            return stream.ToArray();
        }

        /// <summary>Null if it isn't a whole clip.</summary>
        public static CrashClip Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                using var stream = new MemoryStream(bytes);
                using var r = new BinaryReader(stream);
                Must(r.ReadByte() == Version);
                var clip = new CrashClip
                {
                    seed = r.ReadUInt64(), mountain = r.ReadInt32(), origin = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                    samplesPerSecond = r.ReadByte(), frames = r.ReadUInt16(), hitFrame = r.ReadUInt16(), hitCar = r.ReadByte(),
                    speed = r.ReadSingle(), score = r.ReadSingle(),
                };
                clip.cars = new ReplayCar[r.ReadByte()];
                clip.parts = new ReplayPart[r.ReadByte()];
                Must(clip.mountain >= 1 && clip.samplesPerSecond > 0 && clip.frames >= 1 && clip.frames <= MostFrames && clip.hitFrame < clip.frames);
                Must(clip.cars.Length <= MostActors && clip.parts.Length <= MostActors && clip.hitCar < clip.cars.Length);
                Must(IsNumber(clip.origin.X) && IsNumber(clip.origin.Y) && IsNumber(clip.origin.Z) && IsNumber(clip.speed));
                for (int i = 0; i < clip.cars.Length; i++)
                {
                    var car = clip.cars[i] = new ReplayCar
                    {
                        player = r.ReadSByte(), paint = r.ReadUInt64(), look = r.ReadUInt64(), color = r.ReadInt32(), driverColor = r.ReadInt32(),
                        build = r.ReadUInt32(), buildAfter = r.ReadUInt32(), hit = r.ReadSingle(),
                    };
                    ReadPoses(r, car, clip.frames);
                    car.loose = Bytes(r, car.poses.Length);
                    car.torn = Bytes(r, car.poses.Length);
                    car.state = Bytes(r, car.poses.Length);
                }
                for (int i = 0; i < clip.parts.Length; i++)
                {
                    var part = clip.parts[i] = new ReplayPart { kind = r.ReadByte(), index = r.ReadByte(), car = r.ReadByte() };
                    Must(part.car < clip.cars.Length);
                    ReadPoses(r, part, clip.frames);
                }
                int driven = r.ReadUInt16();
                if (driven > 0)
                {
                    clip.truck = new ReplayTruck { first = r.ReadUInt16(), stations = new float[driven] };
                    Must(clip.truck.first + driven <= clip.frames);
                    for (int i = 0; i < driven; i++) Must(IsNumber(clip.truck.stations[i] = r.ReadSingle()));
                }
                Must(stream.Position == stream.Length);
                return clip;
            }
            catch (Exception e) when (e is IOException || e is FormatException) { return null; }
        }

        static void Must(bool ok)
        {
            if (!ok) throw new FormatException("Not a crash clip");
        }

        static bool IsNumber(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        static byte[] Bytes(BinaryReader r, int count)
        {
            var bytes = r.ReadBytes(count);
            Must(bytes.Length == count);
            return bytes;
        }

        static void WritePoses(BinaryWriter w, ReplayActor actor)
        {
            w.Write((ushort)actor.first);
            w.Write((ushort)actor.poses.Length);
            foreach (var pose in actor.poses)
            {
                w.Write(Centimetres(pose.at.X)); w.Write(Centimetres(pose.at.Y)); w.Write(Centimetres(pose.at.Z));
                w.Write(PackTurn(pose.turn));
            }
        }

        static void ReadPoses(BinaryReader r, ReplayActor actor, int frames)
        {
            actor.first = r.ReadUInt16();
            int count = r.ReadUInt16();
            Must(count >= 1 && actor.first + count <= frames);
            actor.poses = new ReplayPose[count];
            for (int i = 0; i < count; i++)
                actor.poses[i] = new ReplayPose { at = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 100f, turn = UnpackTurn(r.ReadUInt32()) };
        }

        static short Centimetres(float metres) => (short)Math.Round(Math.Max(-Reach, Math.Min(Reach, metres)) * 100f);

        // The largest of the four numbers follows from the others, which are then all below this.
        const float Most = 0.70710678f;

        public static uint PackTurn(Quaternion q)
        {
            float length = q.Length();
            if (!(length > 1e-6f)) q = Quaternion.Identity; // NaN too
            else q = Quaternion.Normalize(q);
            Span<float> v = stackalloc float[] { q.X, q.Y, q.Z, q.W };
            int largest = 0;
            for (int i = 1; i < 4; i++) if (Math.Abs(v[i]) > Math.Abs(v[largest])) largest = i;
            float sign = v[largest] < 0f ? -1f : 1f;
            uint packed = (uint)largest;
            for (int i = 0; i < 4; i++)
                if (i != largest) packed = packed << 10 | (uint)Math.Round(Math.Max(0f, Math.Min(1f, (v[i] * sign / Most + 1f) / 2f)) * 1023f);
            return packed;
        }

        public static Quaternion UnpackTurn(uint packed)
        {
            int largest = (int)(packed >> 30);
            Span<float> v = stackalloc float[4];
            float sum = 0f;
            for (int i = 3, shift = 0; i >= 0; i--)
            {
                if (i == largest) continue;
                v[i] = ((packed >> shift & 1023) / 1023f * 2f - 1f) * Most;
                sum += v[i] * v[i];
                shift += 10;
            }
            v[largest] = (float)Math.Sqrt(Math.Max(0f, 1f - sum));
            return Quaternion.Normalize(new Quaternion(v[0], v[1], v[2], v[3]));
        }
    }
}
