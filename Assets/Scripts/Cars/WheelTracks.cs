using System;
using System.Numerics;
using Downhill.Rules.Mountain;

namespace Downhill.Cars
{
    /// <summary>What one wheel is doing to the ground under it.</summary>
    public struct WheelWork
    {
        /// <summary>How fast the car goes, and how fast this wheel is dragged sideways, m/s.</summary>
        public float speed, sideways;
        /// <summary>What the car's brakes and its engine are giving, as shares of all they have. See <see cref="WheelTracks.Effort"/>.</summary>
        public float braking, driving;
        public bool rear, driven;
        /// <summary>The handbrake is pulled, which locks the rear wheels.</summary>
        public bool handbrake;
    }

    /// <summary>What a wheel throws up from one kind of ground, or leaves on it. Colours are as on the screen.</summary>
    public readonly struct GroundLook
    {
        /// <summary>How much, 0..1, from rolling and from slipping.</summary>
        public readonly float rolling, slipping;
        public readonly float r, g, b;

        public GroundLook(float rolling, float slipping, float r, float g, float b) =>
            (this.rolling, this.slipping, this.r, this.g, this.b) = (rolling, slipping, r, g, b);
    }

    /// <summary>
    /// How much dust a wheel throws up and how dark a mark it leaves, from the ground, its speed and how it slips. It
    /// only goes by what every machine knows of every car: how it moves, and its lamps, which also say whether the
    /// handbrake is pulled. The host knows more, but then it would see other marks than its clients. Placeholder numbers, never seen in
    /// play. Plain C#, so it is tested.
    /// </summary>
    public static class WheelTracks
    {
        /// <summary>Sideways, m/s. A car that corners as hard as its tyres can is at about 1.2, so this is a real slide.</summary>
        public const float SlidesFrom = 1.6f, SlidesFully = 7f;
        /// <summary>Slower than this, m/s, a wheel leaves nothing.</summary>
        public const float Crawl = 0.8f;
        /// <summary>
        /// Share of the car's brakes from which the pedal locks its wheels, and how much more locks them altogether. The
        /// handbrake alone has half of them, so it never looks as if the front wheels locked too.
        /// </summary>
        public const float LocksFrom = 0.58f, LocksOver = 0.25f;
        /// <summary>Share of the engine's push from which driven wheels dig in.</summary>
        public const float DigsFrom = 0.5f;

        /// <summary>
        /// How hard the brakes or the engine must be working, as a share of what they have.
        /// </summary>
        /// <param name="change">Change in speed the way it is going, m/s^2.</param>
        /// <param name="downhill">What gravity adds that way, m/s^2.</param>
        /// <param name="most">All they can give, N.</param>
        public static void Effort(float change, float downhill, float mass, float mostBrakes, float mostEngine, bool brakeLamps, out float braking, out float driving)
        {
            float push = (change - downhill) * mass; // what something other than gravity does to the car
            braking = brakeLamps ? EngineSound.Clean(-push / Math.Max(1f, mostBrakes)) : 0f;
            driving = brakeLamps ? 0f : EngineSound.Clean(push / Math.Max(1f, mostEngine));
        }

        static float Slides(in WheelWork w) => EngineSound.Clean((Math.Abs(w.sideways) - SlidesFrom) / (SlidesFully - SlidesFrom));

        /// <summary>Whether it is locked, 0..1. Wheels never stop turning in the car's own sums, so this is only for looks.</summary>
        static float Locks(in WheelWork w) =>
            (w.handbrake && w.rear ? 1f : EngineSound.Clean((w.braking - LocksFrom) / LocksOver)) * EngineSound.Clean(w.speed / 5f);

        static bool Moves(in WheelWork w) => w.speed > Crawl; // and not NaN

        /// <summary>What is thrown up. The colours are those of GroundPaint, paler, as dust is.</summary>
        public static GroundLook Dust(Surface surface, bool icy)
        {
            if (icy) return new GroundLook(0.12f, 0.6f, 0.9f, 0.94f, 1f); // snow and scraped ice, whatever is under it
            switch (surface)
            {
                case Surface.Trail: return new GroundLook(0.6f, 1f, 0.68f, 0.54f, 0.39f);
                case Surface.Grass: return new GroundLook(0.12f, 0.5f, 0.5f, 0.45f, 0.3f);
                case Surface.Scree: return new GroundLook(0.45f, 0.85f, 0.78f, 0.76f, 0.72f);
                case Surface.Trees: return new GroundLook(0.12f, 0.45f, 0.34f, 0.27f, 0.19f);
                default: return new GroundLook(0.08f, 0.3f, 0.4f, 0.35f, 0.36f); // bare rock
            }
        }

        /// <summary>How much dust this wheel makes, 0..1.</summary>
        public static float DustFrom(in WheelWork w, Surface surface, bool icy)
        {
            if (!Moves(w)) return 0f;
            var look = Dust(surface, icy);
            float rolls = EngineSound.Clean((w.speed - 5f) / 20f);
            float digs = w.driven ? 0.7f * EngineSound.Clean((w.driving - DigsFrom) / (1f - DigsFrom)) * EngineSound.Clean(w.speed / 3f) : 0f;
            return EngineSound.Clean(look.rolling * rolls + look.slipping * Math.Max(Math.Max(Slides(w), Locks(w)), digs));
        }

        /// <summary>What a mark looks like. Loose stones and bare rock take none: rolling is 0, as only slipping leaves one.</summary>
        public static GroundLook Mark(Surface surface, bool icy)
        {
            if (surface == Surface.Scree || surface == Surface.Cliff) return default;
            if (icy) return new GroundLook(0f, 0.35f, 0.93f, 0.96f, 1f); // a scratch, paler than the ice
            switch (surface)
            {
                case Surface.Trail: return new GroundLook(0f, 0.65f, 0.2f, 0.13f, 0.08f);
                case Surface.Grass: return new GroundLook(0f, 0.6f, 0.26f, 0.18f, 0.1f); // torn through to the soil
                default: return new GroundLook(0f, 0.5f, 0.09f, 0.06f, 0.04f);
            }
        }

        /// <summary>How strong a mark this wheel leaves, 0..1.</summary>
        public static float MarkFrom(in WheelWork w, Surface surface, bool icy) =>
            Moves(w) ? Mark(surface, icy).slipping * Math.Max(Slides(w), Locks(w)) : 0f;
    }

    public enum TrackStep
    {
        /// <summary>Nothing to draw.</summary>
        None,
        /// <summary>A mark begins here.</summary>
        Begin,
        /// <summary>Draw a piece from the last place to here.</summary>
        Draw,
    }

    /// <summary>
    /// Follows one wheel and says where its mark begins and goes on. A mark ends when the wheel leaves the ground, stops
    /// slipping or is somewhere it can't have rolled to, and the next one never joins on to it.
    /// </summary>
    public struct TrackLine
    {
        /// <summary>A mark begins at the first strength and goes on until the second, so that it doesn't come and go.</summary>
        public const float Begins = 0.08f, GoesOn = 0.03f;
        /// <summary>Metres to a piece, unless a wheel does more in a frame.</summary>
        public const float Piece = 0.4f;
        const float MostSpeed = 70f, Slack = 0.4f; // m/s and metres

        bool on;
        Vector3 from, seen;

        public bool On => on;

        /// <summary>The mark ends here.</summary>
        public void End() => on = false;

        /// <summary>Whether something was moved rather than driving there.</summary>
        /// <param name="tick">
        /// Seconds between physics steps, for a place that only changes with those. A frame can hold one more of them
        /// than fits in its own length, however short it is.
        /// </param>
        public static bool Jumped(Vector3 from, Vector3 to, float dt, float tick) => !(Vector3.Distance(from, to) <= MostSpeed * (dt + tick) + Slack);

        /// <param name="tick">See <see cref="Jumped"/>. The ground under a wheel is only looked for in physics steps.</param>
        /// <param name="strength">From WheelTracks.MarkFrom, and 0 in the air or without a wheel.</param>
        public TrackStep Step(float dt, float tick, Vector3 at, float strength)
        {
            if (!(strength >= (on ? GoesOn : Begins))) { on = false; return TrackStep.None; }
            if (on && Jumped(seen, at, dt, tick)) on = false;
            seen = at;
            if (!on)
            {
                on = true;
                from = at;
                return TrackStep.Begin;
            }
            if (Vector3.Distance(from, at) < Piece) return TrackStep.None;
            from = at;
            return TrackStep.Draw;
        }
    }

    /// <summary>
    /// How old each piece of mark is and how much of it is left. All cars share a fixed number of pieces, and a new one
    /// takes the place of the oldest, which has faded by then.
    /// </summary>
    public sealed class TrackRing
    {
        /// <summary>Seconds a mark stays as it is, and then takes to fade.</summary>
        public const float Stays = 20f, Fades = 15f;
        /// <summary>The oldest share of the pieces fades early, so that none goes out all at once.</summary>
        public const float Early = 0.15f;

        readonly float[] born, strength;
        int next;

        public TrackRing(int pieces)
        {
            born = new float[Math.Max(1, pieces)];
            strength = new float[born.Length];
        }

        public int Count => born.Length;

        /// <summary>The place of a new piece.</summary>
        public int Add(float now, float strong)
        {
            int at = next;
            next = (next + 1) % Count;
            born[at] = now;
            strength[at] = EngineSound.Clean(strong);
            return at;
        }

        public void Remove(int piece) => strength[piece] = 0f;

        public bool Used(int piece) => strength[piece] > 0f;

        /// <summary>How solid it is, 0..1. One that has faded away is gone for good.</summary>
        public float Solid(int piece, float now)
        {
            if (strength[piece] <= 0f) return 0f;
            float left = 1f - EngineSound.Clean((now - born[piece] - Stays) / Fades);
            if (left <= 0f) { strength[piece] = 0f; return 0f; }
            int before = (piece - next + Count) % Count; // how many more until this one's place is needed
            return strength[piece] * left * Math.Min(1f, (before + 1) / Math.Max(1f, Early * Count));
        }
    }

    /// <summary>Turns a rate into whole puffs.</summary>
    public static class PuffRate
    {
        /// <summary>No more than this at once, so that a hitch doesn't end in a cloud.</summary>
        public const int Most = 3;

        /// <param name="owed">The part of a puff left over. Kept by whoever makes them.</param>
        public static int Take(ref float owed, float perSecond, float dt)
        {
            if (!(perSecond > 0f) || !(dt > 0f)) { owed = 0f; return 0; }
            owed += perSecond * dt;
            int now = Math.Min(Most, (int)Math.Min(owed, 100f));
            owed = Math.Min(1f, owed - now);
            return now;
        }
    }

    /// <summary>What comes out from under the bonnet.</summary>
    public struct SmokeLook
    {
        /// <summary>Puffs a second. 0 is no smoke.</summary>
        public float rate;
        /// <summary>Metres across once it has spread, how solid, and from black to white: 0..1.</summary>
        public float size, solid, shade;
        /// <summary>How long a puff lasts, and the share of the car's speed it keeps.</summary>
        public float seconds, follows;
    }

    /// <summary>
    /// How an engine smokes, from the same wear that it is heard by and that lights the dashboard's engine light
    /// (CarReadings.Wear): nothing for a knock, a little white steam once it misses beats, then more of it and darker,
    /// grey once it backfires and the light turns bad. Placeholder numbers. Plain C#, so it is tested.
    /// </summary>
    public static class EngineSmoke
    {
        /// <summary>Wear, 0..1. It begins along with the engine light.</summary>
        public const float From = EngineSound.MissesFrom, Worst = 0.9f;
        /// <summary>What is left of it with the engine off.</summary>
        public const float EngineOff = 0.4f;
        /// <summary>Seconds that a car smokes heavily after it was totalled, whatever its wear. CarSound hisses as long.</summary>
        public const float AfterWreck = 40f;

        /// <param name="sinceWreck">Seconds since this machine saw it being totalled. Endless if it didn't.</param>
        public static SmokeLook Of(float wear, bool running, float sinceWreck)
        {
            float thick = EngineSound.Clean((wear - From) / (Worst - From)) * (running ? 1f : EngineOff);
            thick = Math.Max(thick, EngineSound.Clean((AfterWreck - sinceWreck) / (0.6f * AfterWreck)));
            if (thick <= 0f) return default;
            return new SmokeLook
            {
                rate = 2.5f + 9.5f * thick, size = 0.9f + 1.1f * thick, solid = 0.14f + 0.34f * thick,
                shade = 0.88f - 0.7f * EngineSound.Clean(thick * 1.25f), seconds = 2.1f, follows = 0.35f,
            };
        }

        /// <summary>
        /// The same for someone who looks out of that car through their own eyes, on their machine only: a few faint wisps
        /// that rise in front of the windscreen. They keep up with the car, or they would blow back into the driver's face.
        /// </summary>
        public static SmokeLook FromInside(SmokeLook look)
        {
            look.rate *= 0.5f;
            look.size *= 0.5f;
            look.solid *= 0.3f;
            look.seconds = 1f;
            look.follows = 1f;
            return look;
        }

        /// <summary>
        /// Where it comes out, in the car's own space on the body as modelled: the top of its body box over the front axle,
        /// or just ahead of the cab on one whose cab is over the axle, such as the milk float.
        /// </summary>
        /// <param name="depth">How far forwards from there it spreads, metres.</param>
        public static void Outlet(BodyShape shape, out float y, out float z, out float depth)
        {
            const float clear = 0.1f, most = 0.4f;
            y = shape.boxes[0].Top - 0.05f;
            z = shape.frontAxle;
            for (int i = 1; i < shape.boxes.Length; i++) z = Math.Max(z, shape.boxes[i].Front + clear);
            depth = Math.Max(0f, Math.Min(most, shape.boxes[0].Front - z));
        }
    }
}
