using System;
using System.Collections.Generic;
using System.Numerics;

namespace Downhill.Replay
{
    /// <summary>One car as it is now, for the recorder. Positions are in the mountain's own space.</summary>
    public struct CarSample
    {
        /// <summary>The car itself, only to tell it from the others.</summary>
        public object car;
        public ReplayPose pose;
        public int player, color, driverColor;
        public ulong paint, look;
        public uint build;
        /// <summary>Which body the build has. Another one is another car.</summary>
        public int body;
        public byte loose, torn, state;
        public float speed;
    }

    public struct PartSample
    {
        public object part, car;
        public byte kind, index;
        public ReplayPose pose;
    }

    /// <summary>
    /// Remembers the last few seconds of every car, and keeps the best crash of the run. The memory is all set aside at
    /// the start, apart from the best clip. Plain C#, and only used on the host, which has the physics.
    /// </summary>
    public sealed class CrashRecorder
    {
        sealed class Frame
        {
            public CarSample[] cars;
            public PartSample[] parts;
            public int carCount, partCount;
            public bool truck;
            public float station;
            public Vector3 truckAt;
        }

        struct Knock { public object car; public int frame; public float change; }

        readonly ReplayConfig config;
        readonly Frame[] ring;
        readonly int before, after;
        readonly List<Knock> knocks = new List<Knock>();
        int now = -1; // counts every frame, and % ring.Length is where one is
        int oldest;   // frames before this are forgotten

        // The crash that is still going on.
        object star;
        int centre, opened;
        float hardest;

        public CrashRecorder(ReplayConfig config)
        {
            this.config = config;
            before = (int)(config.before * config.samplesPerSecond);
            after = (int)(config.after * config.samplesPerSecond);
            ring = new Frame[before + after + 2];
            for (int i = 0; i < ring.Length; i++) ring[i] = new Frame { cars = new CarSample[config.cars], parts = new PartSample[config.parts] };
        }

        /// <summary>The best crash since Clear, or null.</summary>
        public CrashClip Best { get; private set; }
        /// <summary>A crash isn't over yet, so keep recording.</summary>
        public bool Busy => star != null;
        /// <summary>Which mountain this is. Set with Move.</summary>
        public ulong Seed { get; private set; }
        public int Mountain { get; private set; }

        /// <summary>For a new run.</summary>
        public void Clear()
        {
            Best = null;
            Forget();
        }

        /// <summary>The cars are on another mountain now. What was still going on is lost.</summary>
        public void Move(ulong seed, int mountain)
        {
            if (seed == Seed && mountain == Mountain) return;
            (Seed, Mountain) = (seed, mountain);
            Forget();
        }

        /// <summary>Drops the last few seconds, for when recording stops. The best clip stays.</summary>
        public void Forget()
        {
            star = null;
            knocks.Clear();
            oldest = now + 1;
            foreach (var frame in ring) // or it would keep cars that have gone
            {
                Array.Clear(frame.cars, 0, frame.cars.Length);
                Array.Clear(frame.parts, 0, frame.parts.Length);
                frame.carCount = frame.partCount = 0;
            }
        }

        /// <summary>Starts the next frame. Add everything to it, then call End.</summary>
        public void Begin()
        {
            now++;
            oldest = Math.Max(oldest, now - ring.Length + 1);
            At(now).carCount = At(now).partCount = 0;
            At(now).truck = false;
        }

        /// <summary>Anything past the most that fits is left out.</summary>
        public void Add(in CarSample car)
        {
            var frame = At(now);
            if (frame.carCount < frame.cars.Length) frame.cars[frame.carCount++] = car;
        }

        public void Add(in PartSample part)
        {
            var frame = At(now);
            if (frame.partCount < frame.parts.Length) frame.parts[frame.partCount++] = part;
        }

        /// <summary>The logging truck is out: its station on the trail, and where that is.</summary>
        public void AddTruck(float station, Vector3 at)
        {
            var frame = At(now);
            (frame.truck, frame.station, frame.truckAt) = (true, station, at);
        }

        /// <summary>Once a crash has run its course, this makes the clip and keeps it if it is the best.</summary>
        public void End()
        {
            knocks.RemoveAll(k => k.frame < oldest);
            if (star == null || now < centre + after) return;
            var clip = Cut();
            star = null;
            if (clip != null && (Best == null || clip.score > Best.score)) Best = clip;
        }

        /// <summary>A car hit something, between two frames.</summary>
        /// <param name="change">In its speed, m/s.</param>
        public void Hit(object car, float change)
        {
            if (now < oldest || !(change > 1f)) return;
            knocks.Add(new Knock { car = car, frame = now, change = change });
            if (change < config.leastHit) return;
            if (star == null) opened = now;
            // A harder one makes it about that instead, but a long tumble has to end some time.
            else if (change <= hardest || now > opened + after) return;
            (star, centre, hardest) = (car, now, change);
        }

        Frame At(int frame) => ring[frame % ring.Length];

        CrashClip Cut()
        {
            int from = Math.Max(oldest, centre - before), to = centre + after;
            int s = IndexOf(At(centre), star);
            if (s < 0) return null; // it was never recorded, or is gone
            var middle = At(centre).cars[s];
            var clip = new CrashClip
            {
                seed = Seed, mountain = Mountain, origin = middle.pose.at, samplesPerSecond = config.samplesPerSecond,
                frames = to - from + 1, hitFrame = centre - from, speed = middle.speed,
            };
            var cars = new List<ReplayCar>();
            var who = new List<object>();
            for (int i = 0; i < At(centre).carCount; i++)
            {
                var car = At(centre).cars[i];
                if (Vector3.Distance(car.pose.at, clip.origin) > config.nearby) continue;
                if (car.car == star) clip.hitCar = cars.Count;
                cars.Add(Cut(car.car, from, to, clip.origin));
                who.Add(car.car);
            }
            clip.cars = cars.ToArray();
            clip.parts = CutParts(who, from, to, clip.origin);
            clip.truck = CutTruck(from, to, clip.origin);
            clip.score = CrashFacts.Of(clip).Score(config);
            return clip;
        }

        /// <summary>One car, from the hit outwards both ways until it isn't there, or jumps, or is another car.</summary>
        ReplayCar Cut(object who, int from, int to, Vector3 origin)
        {
            bool Follows(int a, int b) =>
                IndexOf(At(b), who) is int i && i >= 0 && IndexOf(At(a), who) is int j && At(a).cars[j].body == At(b).cars[i].body && Near(At(a).cars[j].pose, At(b).cars[i].pose, origin);
            int first = centre, last = centre;
            while (first > from && Follows(first, first - 1)) first--;
            while (last < to && Follows(last, last + 1)) last++;

            int count = last - first + 1;
            var known = At(centre).cars[IndexOf(At(centre), who)];
            uint build = At(first).cars[IndexOf(At(first), who)].build, after = At(last).cars[IndexOf(At(last), who)].build;
            var car = new ReplayCar
            {
                first = first - from, player = known.player, paint = known.paint, look = known.look, color = known.color, driverColor = known.driverColor,
                build = build, buildAfter = after, poses = new ReplayPose[count], loose = new byte[count], torn = new byte[count], state = new byte[count],
            };
            for (int i = 0; i < count; i++)
            {
                var sample = At(first + i).cars[IndexOf(At(first + i), who)];
                car.poses[i] = new ReplayPose { at = sample.pose.at - origin, turn = sample.pose.turn };
                car.loose[i] = sample.loose;
                car.torn[i] = sample.torn;
                car.state[i] = (byte)(sample.state | (sample.build != build ? ReplayCar.Rebuilt : 0));
            }
            foreach (var knock in knocks)
                if (knock.car == who && knock.frame >= first && knock.frame <= last) car.hit = Math.Max(car.hit, knock.change);
            return car;
        }

        /// <summary>From the hit outwards both ways, as for a car, if it was near then.</summary>
        ReplayTruck CutTruck(int from, int to, Vector3 origin)
        {
            if (!At(centre).truck || Vector3.Distance(At(centre).truckAt, origin) > config.nearby) return null;
            bool Follows(int a, int b) => At(b).truck && Math.Abs(At(a).station - At(b).station) <= config.teleport / config.samplesPerSecond;
            int first = centre, last = centre;
            while (first > from && Follows(first, first - 1)) first--;
            while (last < to && Follows(last, last + 1)) last++;
            var truck = new ReplayTruck { first = first - from, stations = new float[last - first + 1] };
            for (int i = 0; i < truck.stations.Length; i++) truck.stations[i] = At(first + i).station;
            return truck;
        }

        ReplayPart[] CutParts(List<object> cars, int from, int to, Vector3 origin)
        {
            var parts = new List<ReplayPart>();
            var seen = new HashSet<object>();
            foreach (bool rocks in new[] { false, true }) // rocks only get the room that is left
            for (int f = from; f <= to; f++)
            for (int i = 0; i < At(f).partCount; i++)
            {
                var start = At(f).parts[i];
                if (start.kind == ReplayPart.Rock != rocks || parts.Count == config.parts || seen.Contains(start.part)) continue;
                int car = rocks ? 0 : cars.IndexOf(start.car);
                if (Vector3.Distance(start.pose.at, origin) > config.nearby)
                {
                    if (!rocks) seen.Add(start.part);
                    continue; // a rock may still roll into it
                }
                seen.Add(start.part);
                if (car < 0) continue;
                var poses = new List<ReplayPose>();
                var before = start.pose;
                for (int g = f; g <= to; g++)
                {
                    int at = -1;
                    for (int j = 0; j < At(g).partCount; j++) if (At(g).parts[j].part == start.part) at = j;
                    if (at < 0 || !Near(before, At(g).parts[at].pose, origin)) break; // someone picked it up, say
                    before = At(g).parts[at].pose;
                    poses.Add(new ReplayPose { at = before.at - origin, turn = before.turn });
                }
                if (poses.Count > 0) parts.Add(new ReplayPart { kind = start.kind, index = start.index, car = car, first = f - from, poses = poses.ToArray() });
            }
            return parts.ToArray();
        }

        /// <summary>It can have got from one to the other by itself, and is still near enough to send.</summary>
        bool Near(in ReplayPose a, in ReplayPose b, Vector3 origin) =>
            Vector3.Distance(a.at, b.at) <= config.teleport / config.samplesPerSecond && Vector3.Distance(b.at, origin) < ReplayCodec.Reach;

        static int IndexOf(Frame frame, object car)
        {
            for (int i = 0; i < frame.carCount; i++) if (frame.cars[i].car == car) return i;
            return -1;
        }
    }
}
