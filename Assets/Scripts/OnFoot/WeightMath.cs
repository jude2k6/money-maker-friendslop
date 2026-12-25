using System;

namespace Downhill.OnFoot
{
    /// <summary>Where a rider has their weight on something from SledMath, and what it is doing with that. Kept by whoever simulates it.</summary>
    public struct RideWeight
    {
        /// <summary>To the right of the middle and ahead of it, -1..1.</summary>
        public float side, along;
        /// <summary>How fast the ride is turning because of it, radians a second, right being positive.</summary>
        public float turning;
        /// <summary>It has just been caught from slipping, 1 at first and then down to 0: see WeightMath.CatchLasts.</summary>
        public float caught;

        /// <summary>Tucked in, and paddling with their hands while it is slow, 0..1.</summary>
        public float Tuck => Math.Max(0f, along);
        /// <summary>Leaning back with their feet down, 0..1.</summary>
        public float Brake => Math.Max(0f, -along);
    }

    /// <summary>
    /// Steering by shifting weight. The rider's keys or stick only say where they want their weight. It takes a moment to
    /// get there, and a moment to come back to the middle, and the ride turns by where it is now. Used by Sled, and
    /// TrolleyMath has what it does to a trolley's balance. Plain C#, so it is tested. How the rides differ is in SledSpec.
    /// PLACEHOLDER numbers, never playtested.
    /// </summary>
    public static class WeightMath
    {
        /// <summary>Weight goes back to the middle this many times as quickly as it goes out, so letting go is always quick.</summary>
        const float BackFaster = 1.6f;
        /// <summary>
        /// Someone who does nothing puts their feet down when it starts to roll backwards, this much at the most, and up to
        /// this speed, m/s. So it turns round about where it stands instead of going down the mountain the wrong way round.
        /// </summary>
        const float HoldsBack = 0.7f, StillSlow = 4f;
        /// <summary>Share of what its hold on the ground allows (SledSpec.corner) that a ride uses by itself to come round to face downhill, while the weight is in the middle. More, and it would be hard to hold on a line across a slope.</summary>
        const float FindsDownhill = 0.3f;
        /// <summary>And the most of it, radians a second, for each metre the ground drops in one. Slow, it comes round quickly, before it is off backwards.</summary>
        const float FindsDownhillMost = 6f;
        /// <summary>The same share for following a rope. Less than tips a trolley.</summary>
        const float FollowsRope = 0.6f;
        /// <summary>It uses all of that this many times sooner than at a right angle to the rope, or it would swing out wide behind a car in a bend.</summary>
        const float RopeGain = 2.5f;
        /// <summary>A tray keeps its hold with up to this much weight to one side, 0..1. More than a key and forwards or back together, which is 0.71.</summary>
        const float SpinsFrom = 0.8f;
        /// <summary>It only spins above the first of these speeds, and is at its worst from the second, m/s.</summary>
        const float SpinSlow = 7f, SpinFast = 11f;

        /// <summary>
        /// How far round it is from the way it goes before a spin has all of its force, radians, and the share of it there is
        /// at once. So a slip starts gently, and feeds itself from there.
        /// </summary>
        const float SpinFeeds = 0.5f, SpinStarts = 0.25f;
        /// <summary>
        /// Weight against a slip catches it, for rides that spin: they come round faster the further they are off, this much for
        /// each radian, in radians a second, so they are already slowing down when they point the way they go. They answer to it this
        /// quickly, as SledSpec.answers. Without it, fighting a spin only started another one the other way.
        /// </summary>
        const float CatchRate = 3.5f, CatchAnswers = 9f;
        /// <summary>It is all catching from this far off, radians, and from this speed, m/s.</summary>
        const float CatchFrom = 0.2f, CatchSpeed = 3f;
        /// <summary>
        /// Once caught from this far off, radians, or all of it from the second, the weight that did it does nothing more for
        /// this long, seconds. That is the time to let go of a key, before it slips off the other way.
        /// </summary>
        const float CatchLow = 0.25f, CatchHigh = 0.6f, CatchLasts = 0.7f;

        /// <summary>One step of moving their weight to where they want it.</summary>
        /// <param name="right">Where they want it, as seen from the ride, -1..1, and <paramref name="forward"/> along it. Nonsense from the network is the middle.</param>
        /// <param name="speed">How fast the ride goes the way it points, m/s.</param>
        public static void Shift(SledSpec spec, ref RideWeight weight, float right, float forward, float speed, float dt)
        {
            if (right == 0f && forward == 0f && speed < 0f && speed > -StillSlow) forward = -Math.Min(HoldsBack, -speed);
            weight.side = Towards(weight.side, Wanted(right), spec.shifts * dt);
            weight.along = Towards(weight.along, Wanted(forward), spec.shifts * dt);
        }

        static float Wanted(float share) => float.IsNaN(share) || float.IsInfinity(share) ? 0f : Math.Max(-1f, Math.Min(1f, share));

        static float Towards(float from, float to, float step)
        {
            if (from * to <= 0f || Math.Abs(to) < Math.Abs(from)) step *= from == 0f ? 1f : BackFaster;
            return from < to ? Math.Min(to, from + step) : Math.Max(to, from - step);
        }

        /// <summary>
        /// One step of turning by the weight, or, while the weight is in the middle, towards where it is pulled.
        /// </summary>
        /// <param name="speed">Over the ground, m/s. The faster, the wider it turns.</param>
        /// <param name="off">How far to the right of the way it goes it points, radians. Only matters to a ride that spins.</param>
        /// <param name="pullAcross">Gravity across the ride, m/s^2, <paramref name="pullAlong"/> along it and <paramref name="press"/> into the ground.</param>
        /// <param name="ropeAcross">Which way a rope pulls, to its right and <paramref name="ropeAhead"/> ahead of it. As long as the rope is taut, 0..1.</param>
        /// <param name="surface">Grip of the ground it is on, 0..1. See SledMath.Footing.</param>
        /// <returns>How fast to turn, radians a second, right being positive.</returns>
        public static float Turn(SledSpec spec, ref RideWeight weight, float speed, float off, float pullAcross, float pullAlong, float press, float ropeAcross, float ropeAhead, float dt, float surface = 1f)
        {
            float corner = spec.corner * SledMath.Footing(surface), answers = spec.answers;
            float size = Math.Abs(weight.side), most = Math.Min(spec.turn, corner / Math.Max(speed, 0.1f)), wanted = weight.side * most;
            if (spec.spin > 0f)
            {
                float outwards = weight.side < 0f ? -off : off; // how far it has already slipped the way they lean
                float rate = most + (spec.spin - most) * SpinShare(size, speed) * (SpinStarts + (1f - SpinStarts) * Clamp01(outwards / SpinFeeds));
                float caught = size * Clamp01(-outwards / CatchFrom) * Clamp01(speed / CatchSpeed);
                rate += (Math.Min(spec.spin, CatchRate * Math.Abs(off)) - rate) * caught;
                weight.caught = Math.Max(weight.caught - (1f - caught) * dt / CatchLasts, caught * Clamp01((Math.Abs(off) - CatchLow) / (CatchHigh - CatchLow)));
                float rests = Clamp01(2f * weight.caught);
                answers += (CatchAnswers - answers) * Math.Max(caught, rests);
                wanted = weight.side * rate * (caught + (1f - caught) * (1f - rests));
            }

            float taut = Math.Min(1f, (float)Math.Sqrt(ropeAcross * ropeAcross + ropeAhead * ropeAhead)), byItself = 0f;
            if (taut > 0f) byItself += taut * Math.Min(spec.turn, FollowsRope * corner / Math.Max(speed, 0.1f)) * Math.Max(-1f, Math.Min(1f, RopeGain * Round(ropeAcross / taut, ropeAhead)));
            // Only where it is steep enough to slide at all, or it would turn round on the flat.
            float pull = (float)Math.Sqrt(pullAcross * pullAcross + pullAlong * pullAlong), holds = spec.glide * press;
            float steep = Clamp01((pull - holds) / Math.Max(0.01f, holds));
            if (steep > 0f) byItself += (1f - taut) * (pullAlong < 0f ? 1f : 1f - weight.Brake) * steep * Math.Min(FindsDownhillMost * pull / press, FindsDownhill * corner / Math.Max(speed, 0.1f)) * Round(pullAcross / pull, pullAlong);
            wanted += (1f - size) * byItself;
            // Eased exactly, so that the length of the step makes no difference.
            weight.turning = wanted + (weight.turning - wanted) * (float)Math.Exp(-answers * dt);
            return weight.turning;
        }

        /// <summary>Which way round, and how much of it: as the sine up to a quarter turn, and all of it from there.</summary>
        static float Round(float across, float ahead) => ahead >= 0f ? across : across < 0f ? -1f : 1f;

        static float SpinShare(float size, float speed) =>
            Clamp01((size - SpinsFrom) / (1f - SpinsFrom)) * Clamp01((speed - SpinSlow) / (SpinFast - SpinSlow));

        /// <summary>Share of its hold sideways that it has with the weight where it is. More with an edge dug in.</summary>
        public static float Grip(SledSpec spec, in RideWeight weight) => 1f + spec.dig * Math.Abs(weight.side);

        // ---------- To show it ----------

        const int Steps = 7, Row = 2 * Steps + 1;

        /// <summary>Both ways in one byte, for everyone who only watches. 0 is the middle.</summary>
        public static sbyte Pack(in RideWeight weight) => (sbyte)(Step(weight.side) * Row + Step(weight.along));

        static int Step(float share) => share >= -1f && share <= 1f ? (int)Math.Round(share * Steps) : 0;

        /// <summary>To a seventh of what it was. Any byte is safe.</summary>
        public static RideWeight Unpack(sbyte packed)
        {
            const int middle = Steps * Row + Steps;
            int at = Math.Max(0, Math.Min(2 * middle, packed + middle));
            return new RideWeight { side = (at / Row - Steps) / (float)Steps, along = (at % Row - Steps) / (float)Steps };
        }

        static float Clamp01(float v) => Math.Max(0f, Math.Min(1f, v));
    }
}
