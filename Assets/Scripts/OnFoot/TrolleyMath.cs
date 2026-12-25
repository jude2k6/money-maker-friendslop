using System;

namespace Downhill.OnFoot
{
    /// <summary>What a trolley's wheels and balance are up to. Kept by whoever simulates it, and never sent.</summary>
    public struct TrolleyState
    {
        /// <summary>How far it leans from the ground it is on, radians, to its right being positive, and how fast that changes.</summary>
        public float lean, leanRate;
        /// <summary>How hard its castors shake it, as the turning they add, radians a second, and where they are in their swing, radians.</summary>
        public float shake, swing;
    }

    /// <summary>
    /// What makes a shopping trolley worse than a sled: its castors shimmy at speed, it is taller than it is wide and so
    /// tips over in turns, and it rolls away when nobody holds it. Used by Sled, on top of SledMath. Plain C#, so it is
    /// tested. Everything depends only on the state and the time step, so nothing is random. PLACEHOLDER numbers, never
    /// playtested.
    /// </summary>
    public static class TrolleyMath
    {
        // ---------- Castors ----------

        /// <summary>The castors start to shimmy above this, m/s. A stroll is safe, and so is a well braked trolley.</summary>
        public const float ShimmyFrom = 8f;
        /// <summary>Turning they add for each m/s above that, radians a second, and the most of it.</summary>
        const float ShakePerSpeed = 0.07f, ShakeMost = 0.8f;
        /// <summary>How fast they swing, radians a second. Under two swings a second, slow enough to see and to feel coming.</summary>
        const float SwingRate = 11f;
        /// <summary>Seconds for the shimmy to build up, and to die down. It takes longer to come, so there is time to do something.</summary>
        const float ShakeBuilds = 1.5f, ShakeDies = 0.4f;
        /// <summary>Share of the shimmy that a little weight to one side takes away, since castors with a load on one side stop flapping, and that feet down take away.</summary>
        const float GentleCalms = 0.6f, BrakeCalms = 0.9f;
        /// <summary>Weight up to this far to one side is a little, 0..1. All of it calms nothing.</summary>
        const float Gentle = 0.5f;

        // ---------- Balance ----------

        /// <summary>The wheels stand in from the sides of its shape, which has the handle and the basket in it.</summary>
        const float TrackShare = 0.72f;
        /// <summary>How far above the saddle a rider's weight is, and that of what they hold. Metres.</summary>
        const float RiderAbove = 0.15f, LoadAbove = 0.4f;
        /// <summary>How far the frame gives before the wheels on one side leave the ground, radians. This is the warning.</summary>
        public const float Gives = 0.1f;
        /// <summary>Leaning further than this it is lost and throws the rider, radians. Past its balance, so there is still a moment to save it.</summary>
        public const float Lost = 0.7f;
        /// <summary>Its size along the roll, as a radius, metres. Together with its height it says how slowly it goes over. Larger than it really is, for time to do something about it.</summary>
        const float RollRadius = 1f;
        /// <summary>How quickly rocking dies down with all wheels on the ground, and on two. Shares of its speed a second.</summary>
        const float FirmDamping = 6f, LooseDamping = 0.5f;
        /// <summary>And when it comes back down on all of them, which takes most of the swing out of it. Less, and saving it one way throws it over the other.</summary>
        const float LandsDamping = 20f;
        /// <summary>Share of the sideways grip that goes when the rider puts their feet down, as skidding wheels hold less. The turn gets wider instead.</summary>
        const float BrakeEases = 0.6f;
        /// <summary>
        /// How far to one side they can get the weight of the whole thing, metres. That holds it down in a turn they lean
        /// into, and pulls it over in one they lean out of. Little enough that the wheels can still tip it: see SledSpec.edge.
        /// </summary>
        const float WeightOut = 0.06f;
        /// <summary>How much further out the ground holds it up with a foot on the low side, metres.</summary>
        const float FootOut = 0.3f;

        /// <summary>From the middle to the wheels on one side, for a shape this wide.</summary>
        public static float HalfTrack(float width) => width * 0.5f * TrackShare;

        /// <summary>How high the weight is with someone in it. Something heavy in their arms makes it easier to tip.</summary>
        public static float CentreHeight(float weight, float height, float saddle, float riderKg, float loadKg) =>
            (weight * height * 0.5f + riderKg * (saddle + RiderAbove) + loadKg * (saddle + LoadAbove)) / (weight + riderKg + loadKg);

        /// <summary>
        /// One step with a rider on the ground: SledMath.Slide, and what the castors and the balance make of it. See there
        /// for what isn't explained here. Their weight turns it in WeightMath.Turn. All it does here is hold up the side it is on.
        /// </summary>
        /// <returns>What the castors add to its turning, radians a second, right being positive.</returns>
        public static float Ride(SledSpec spec, ref TrolleyState state, ref float along, ref float across, float pullAlong, float pullAcross, float press,
            in RideWeight weight, float halfTrack, float centreHeight, float dt, float surface = 1f)
        {
            float turning = Shimmy(ref state, (float)Math.Sqrt(along * along + across * across), weight.side, weight.Brake, dt);

            float brake = weight.Brake, grip = 1f - BrakeEases * brake;
            // What the wheels do to it sideways, which is what tips it. That includes holding it on a side slope. The
            // rider's feet and the air don't count. On ice the wheels hold too badly to tip it, and it slides out instead.
            float slip = across + pullAcross * dt, hold = spec.edge * grip * surface * press;
            float side = -Math.Max(-hold, Math.Min(hold, slip / dt));
            SledMath.Slide(spec, ref along, ref across, pullAlong, pullAcross, press, weight.Tuck, brake, dt, grip, surface: surface);
            Lean(ref state, side, press, halfTrack, centreHeight, WeightOut * weight.side, FootOut * brake, dt);
            return turning;
        }

        /// <summary>In the air nothing holds or tips it, and the castors spin down.</summary>
        public static void Fly(ref TrolleyState state, float dt)
        {
            Shimmy(ref state, 0f, 0f, 0f, dt);
            state.lean = state.leanRate = 0f;
        }

        static float Shimmy(ref TrolleyState state, float speed, float side, float brake, float dt)
        {
            float most = Math.Min(ShakeMost, Math.Max(0f, speed - ShimmyFrom) * ShakePerSpeed);
            float turned = Math.Abs(side);
            float gentle = turned < Gentle ? Math.Min(1f, turned / (Gentle * 0.25f)) : Math.Max(0f, (1f - turned) / (1f - Gentle));
            most *= (1f - GentleCalms * gentle) * (1f - BrakeCalms * brake);
            // Eased exactly, so that the length of the step makes no difference.
            state.shake = most + (state.shake - most) * (float)Math.Exp(-dt / (most > state.shake ? ShakeBuilds : ShakeDies));
            state.swing = (state.swing + SwingRate * dt) % (2f * (float)Math.PI);
            return state.shake * (float)Math.Sin(state.swing);
        }

        /// <summary>
        /// Rocks on its wheels while they are all on the ground, and then goes over the ones on the outside like a
        /// pendulum stood on its end: slowly at first, and then not.
        /// </summary>
        /// <param name="side">What the ground does to it sideways, m/s^2, right being positive.</param>
        /// <param name="weightAt">How far to the right the rider's leaning puts the weight of it all, metres.</param>
        /// <param name="held">How much further out than its wheels it is held up, metres.</param>
        static void Lean(ref TrolleyState state, float side, float press, float halfTrack, float centreHeight, float weightAt, float held, float dt)
        {
            float size = Math.Abs(state.lean), way = state.lean < 0f ? -1f : 1f;
            float over = Math.Max(0f, size - Gives), sin = (float)Math.Sin(over), cos = (float)Math.Cos(over); // the rest is the frame giving
            float inertia = centreHeight * centreHeight + halfTrack * halfTrack + RollRadius * RollRadius;
            // Its weight holds it down until it is out past the wheels. Below that the frame carries part of it.
            float rights = press * ((halfTrack + held) * cos - centreHeight * sin) * Math.Min(1f, size / Gives);
            float tips = -side * way * (centreHeight * cos + halfTrack * sin);
            state.leanRate += (way * (tips - rights) + press * weightAt * cos) / inertia * dt;
            state.leanRate /= 1f + (size >= Gives ? LooseDamping : state.lean * state.leanRate < 0f ? LandsDamping : FirmDamping) * dt;
            state.lean += state.leanRate * dt;
        }

        // ---------- With nobody in it ----------

        /// <summary>How it rolls empty: worse than with a rider's weight on the wheels, so that it never gets as fast as they do.</summary>
        static readonly SledSpec Empty = new SledSpec { name = "empty trolley", glide = 0.045f, edge = 0.4f, air = 0.02f };
        /// <summary>Standing, it stays put on ground less steep than this, drop per metre. Steeper than the camps, which would otherwise empty themselves.</summary>
        public const float RollsFrom = 0.07f;
        /// <summary>Slower than this it counts as standing, m/s.</summary>
        public const float Standing = 0.15f;
        /// <summary>How fast its front swings round to face downhill, radians a second. Without it one left across the slope would never go.</summary>
        const float SwingsRound = 1.2f;
        /// <summary>
        /// After rolling this many seconds its wheels jam, over this many more, and it stops whatever the slope. Or it would
        /// go all the way to the next camp, with everyone being told where it is, and nobody would see it again.
        /// </summary>
        const float RollsFor = 12f, JamsOver = 6f;
        /// <summary>Drag of jammed wheels, as a share of its weight. More than the steepest trail pulls.</summary>
        const float Jammed = 0.6f;
        /// <summary>Standing for this long, seconds, it is left to the physics engine, which can put it to sleep.</summary>
        public const float RestsAfter = 1f;
        /// <summary>However it is still moving by now, seconds, that is no longer rolling: it has slid into a ravine, say. It is left to the physics engine too.</summary>
        public const float GivesUpAfter = 40f;
        /// <summary>A knock from something that moves sets a standing one off, as the change in its speed, m/s. Less is only leaning on it.</summary>
        public const float SetOffBy = 1f;

        /// <summary>
        /// An empty one coming at someone on foot this fast knocks them over, m/s. A little under a run, so one that has only
        /// just set off is no danger. Slower, it shoves them.
        /// </summary>
        public const float BowlsOver = 4.5f;
        /// <summary>For this long, seconds, it can't knock over whoever was in it last, and nobody a second time. The second is longer than anyone stays down.</summary>
        public const float SparesRider = 3f, SparesHit = 6f;
        /// <summary>Share of its speed that someone it knocks over is thrown at.</summary>
        public const float ThrowsOn = 0.6f;

        /// <summary>Whether it knocks someone over.</summary>
        /// <param name="towards">How fast it was going towards them, m/s, whatever they did. So running into one that stands is harmless.</param>
        /// <param name="closing">How fast it came nearer, m/s. Less than that when they run away from it.</param>
        public static bool KnocksOver(float towards, float closing) => Math.Min(towards, closing) >= BowlsOver;

        /// <summary>One step of rolling away empty. The same as SledMath.Slide otherwise.</summary>
        /// <param name="rolled">Seconds since it was let go.</param>
        /// <returns>How fast to turn, radians a second, right being positive.</returns>
        public static float Roll(ref float along, ref float across, float pullAlong, float pullAcross, float press, float rolled, float dt, float surface = 1f)
        {
            float pull = (float)Math.Sqrt(pullAlong * pullAlong + pullAcross * pullAcross);
            bool stays = along * along + across * across < Standing * Standing && pull < RollsFrom * press;
            float jam = Math.Max(0f, Math.Min(1f, (rolled - RollsFor) / JamsOver));
            SledMath.Slide(Empty, ref along, ref across, pullAlong, pullAcross, press, 0f, 0f, dt, 1f, Jammed * jam + (stays ? RollsFrom : 0f), surface);
            return stays || pull <= 0f ? 0f : SwingsRound * (1f - jam) * pullAcross / pull;
        }
    }
}
