using System;
using Downhill.Rules;
using Downhill.Rules.Garage;
using Downhill.Sound;

namespace Downhill.Cars
{
    /// <summary>What sort of engine a body has. Placeholder numbers, never listened to in the game.</summary>
    public sealed class EngineKind
    {
        public SoundId smooth, strained, horn;
        /// <summary>How fast the loops are played when idling and flat out.</summary>
        public float low, high;
        /// <summary>Loudness when idling, 0..1. An electric motor is silent.</summary>
        public float idle;
        public float loud;
        public int gears;
        /// <summary>What always rattles about in it, and how much. The own car's is worked out from its damage.</summary>
        public SoundId loose;
        public float looseness;

        static readonly EngineKind own = new EngineKind
        {
            smooth = SoundId.EngineOwn, strained = SoundId.StrainOwn, horn = SoundId.HornOwn,
            low = 0.85f, high = 2.9f, idle = 0.35f, loud = 0.5f, gears = 4, loose = SoundId.LooseMetal, looseness = 0.08f,
        };

        // In LoanerBody order.
        static readonly EngineKind[] loaners =
        {
            new EngineKind // with its bottles
            {
                smooth = SoundId.EngineMilkFloat, strained = SoundId.StrainMilkFloat, horn = SoundId.HornMilkFloat,
                low = 0.3f, high = 1.7f, idle = 0f, loud = 0.35f, gears = 1, loose = SoundId.RattleChina, looseness = 0.5f,
            },
            new EngineKind
            {
                smooth = SoundId.EngineGolfCart, strained = SoundId.StrainGolfCart, horn = SoundId.HornGolfCart,
                low = 0.7f, high = 2.5f, idle = 0.3f, loud = 0.4f, gears = 1, loose = SoundId.LooseMetal, looseness = 0.2f,
            },
            new EngineKind // with its passenger
            {
                smooth = SoundId.EngineHearse, strained = SoundId.StrainHearse, horn = SoundId.HornHearse,
                low = 0.7f, high = 2.1f, idle = 0.4f, loud = 0.5f, gears = 3, loose = SoundId.RattleWood, looseness = 0.35f,
            },
        };

        public static EngineKind Of(LoanerBody? body) => body is LoanerBody b && (int)b < loaners.Length ? loaners[(int)b] : own;
    }

    /// <summary>What an engine is going through.</summary>
    public struct EngineWork
    {
        public bool running;
        /// <summary>Speed as a share of the fastest it goes, 0..1.</summary>
        public float pace;
        /// <summary>How hard it is being asked to push, 0..1.</summary>
        public float push;
        /// <summary>How hard that is for it: uphill, loaded or towing. 0..1.</summary>
        public float labour;
        /// <summary>How broken it is, 0..1.</summary>
        public float wear;
        /// <summary>Power for its weight, where 1 is the stock car.</summary>
        public float tone;
    }

    /// <summary>
    /// How an engine sounds from one moment to the next: its gears, idling, straining, starting and, once it is damaged,
    /// missing beats, knocking and backfiring. Free of Unity, so it is tested.
    /// </summary>
    public sealed class EngineSound
    {
        /// <summary>Loudness of each loop, 0..1, and how fast the first two are played.</summary>
        public float Smooth { get; private set; }
        public float Strained { get; private set; }
        public float Clatter { get; private set; }
        public float Pitch { get; private set; } = 1f;
        /// <summary>From idling to flat out, 0..1.</summary>
        public float Revs { get; private set; }
        public int Gear { get; private set; }
        /// <summary>It runs, and has finished starting.</summary>
        public bool Turning { get; private set; }

        /// <summary>True for one step when it happens.</summary>
        public bool Started { get; private set; }
        public bool Stopped { get; private set; }
        public bool Backfired { get; private set; }

        /// <summary>How worn it has to be to miss beats, and to backfire.</summary>
        public const float MissesFrom = 0.25f, BackfiresFrom = 0.45f;
        const float CrankTime = 0.75f;
        readonly SeededRandom random;
        bool known, wasRunning;
        float crank, nextMiss, miss, nextBang = 3f;
        double clock;

        public EngineSound(ulong seed) => random = new SeededRandom(seed);

        /// <summary>The car has just appeared, or got another engine. Nobody hears this one start.</summary>
        public void Reset()
        {
            known = Turning = false;
            Gear = 0;
            Revs = 0f;
        }

        public void Step(float dt, EngineKind kind, in EngineWork w)
        {
            dt = dt > 0f ? Math.Min(dt, 0.1f) : 0f;
            clock += dt;
            float pace = Clean(w.pace), push = Clean(w.push), labour = Clean(w.labour), wear = Clean(w.wear);
            Started = known && w.running && !wasRunning && kind.idle > 0f;
            Stopped = known && !w.running && wasRunning && kind.idle > 0f;
            Backfired = false;
            if (Started) crank = CrankTime;
            known = true;
            wasRunning = w.running;
            crank = Math.Max(0f, crank - dt);
            Turning = w.running && crank <= 0f;
            if (!Turning)
            {
                Smooth = Strained = Clatter = Revs = 0f;
                return;
            }

            float wanted = Shift(pace, kind.gears);
            wanted = Math.Max(wanted, push * 0.3f) * (1f - 0.25f * labour * push); // it bogs down
            Revs += (wanted - Revs) * (1f - (float)Math.Exp(-dt * (wanted > Revs ? 7f : 4f)));
            Misfire(dt, wear, push);

            bool missing = miss > 0f;
            float wander = 0.04f * wear * (float)Math.Sin(clock * 5.3) + 0.03f * wear * (float)Math.Sin(clock * 12.1);
            float tone = w.tone > 0f ? Math.Max(0.85f, Math.Min(1.18f, (float)Math.Pow(w.tone, 0.2))) : 1f;
            Pitch = Math.Max(0.1f, (kind.low + (kind.high - kind.low) * Revs) * tone * (1f + wander) * (missing ? 0.88f : 1f));

            float strain = push * (0.25f + 0.75f * labour);
            float loud = (kind.idle + (1f - kind.idle) * Math.Min(1f, 0.55f * Revs + 0.45f * push)) * kind.loud * (missing ? 0.25f : 1f);
            Smooth = loud * (1f - 0.6f * strain);
            Strained = loud * strain;
            Clatter = kind.idle > 0f ? wear * wear * (0.12f + 0.25f * Revs) * (missing ? 0.4f : 1f) : 0f;
        }

        /// <summary>Goes up and down through the gears, and says how fast that has it turning.</summary>
        float Shift(float pace, int gears)
        {
            float at = pace * gears;
            if (at > Gear + 1 && Gear < gears - 1) Gear++;
            else if (at < Gear - 0.25f && Gear > 0) Gear--; // later down than up, or it would hunt between two
            float through = Math.Max(0f, Math.Min(1f, at - Gear));
            return Gear == 0 ? through : 0.4f + 0.6f * through;
        }

        void Misfire(float dt, float wear, float push)
        {
            miss = Math.Max(0f, miss - dt);
            nextMiss -= dt;
            nextBang -= dt;
            if (wear < MissesFrom)
            {
                miss = 0f;
                return;
            }
            if (nextMiss <= 0f)
            {
                nextMiss = random.Range(0.12f, 1.6f - 1.1f * wear);
                miss = random.Range(0.04f, 0.05f + 0.09f * wear);
            }
            if (nextBang > 0f) return;
            nextBang = random.Range(2f, 9f) * (1.6f - wear);
            // Mostly when it is let off after working.
            Backfired = wear > BackfiresFrom && Revs > 0.3f && random.Chance(push < 0.2f ? 0.9f : 0.35f);
        }

        /// <summary>How hard the driver asks it to push, 0..1. Not at all while the pedal is a brake.</summary>
        /// <param name="throttle">-1..1, negative for the brake and reverse pedal.</param>
        /// <param name="speed">Forwards, m/s, negative going backwards.</param>
        /// <param name="stopping">The brake pedal holds the car at a stop, so it doesn't reverse (StopHold).</param>
        public static float Asked(float throttle, float speed, bool stopping) =>
            stopping || LampRules.Braking(throttle, speed) ? 0f : Clean(Math.Abs(throttle));

        /// <param name="weight">The car with all it carries, compared to empty.</param>
        /// <param name="tow">How tight its tow rope is, 0..1.</param>
        public static float Labour(float uphill, float weight, float tow) => Clean(uphill * 2.2f + (weight - 1f) * 0.8f + tow * 0.5f);

        internal static float Clean(float v) => v > 0f ? Math.Min(v, 1f) : 0f; // NaN is 0
    }
}
