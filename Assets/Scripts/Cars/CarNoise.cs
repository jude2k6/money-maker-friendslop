using System;
using System.Numerics;
using Downhill.Rules.Mountain;
using Downhill.Sound;

namespace Downhill.Cars
{
    /// <summary>
    /// The car's damage as it was a moment ago. What has got worse since is what there is to hear, and every machine
    /// has the damage, so crashes need no messages of their own.
    /// </summary>
    public struct DamageHeard
    {
        float axle, jam, brakes, glass, loose0, loose1, loose2, loose3;
        CarPanels panels, torn;
        int gone;
        byte restores;

        public static DamageHeard Of(CarDamageState d) => new DamageHeard
        {
            axle = d.axleBend, jam = d.steeringJam, brakes = d.brakeFade, glass = d.windshield, panels = d.loosePanels, torn = d.tornPanels,
            loose0 = d.wheelLoose[0], loose1 = d.wheelLoose[1], loose2 = d.wheelLoose[2], loose3 = d.wheelLoose[3],
            gone = Missing(d), restores = d.restores,
        };

        static int Missing(CarDamageState d)
        {
            int mask = 0;
            for (int i = 0; i < CarDamageState.WheelCount; i++) if (d.wheelDetached[i]) mask |= 1 << i;
            return mask;
        }

        /// <summary>What happened between then and now.</summary>
        public DamageNews Since(in DamageHeard before)
        {
            // Damage from earlier that a new car is given back. Nothing has just happened.
            if (restores != before.restores) return default;
            // The other way round from CarDamage.ApplyHit.
            float hit = Math.Max(Math.Abs(axle - before.axle) / 0.5f, Math.Max((brakes - before.brakes) / 0.3f, Math.Abs(jam - before.jam) / 0.5f));
            hit = Math.Max(hit, Math.Max(Math.Max(loose0 - before.loose0, loose1 - before.loose1), Math.Max(loose2 - before.loose2, loose3 - before.loose3)) / 0.7f);
            var news = new DamageNews
            {
                wheelOff = (gone & ~before.gone) != 0,
                glass = Math.Max(0f, glass - before.glass),
                sprung = (panels & ~before.panels) != 0,
                torn = (torn & ~before.torn) != 0,
                repaired = Total < before.Total - 0.001f,
            };
            if (news.wheelOff) hit = Math.Max(hit, 0.4f);
            if (!news.repaired) news.severity = Math.Max(0f, Math.Min(1f, hit));
            return news;
        }

        float Total => Math.Abs(axle) + Math.Abs(jam) + brakes + glass + loose0 + loose1 + loose2 + loose3 + Bits(gone) + Bits((int)panels) + Bits((int)torn);

        static int Bits(int v)
        {
            int count = 0;
            for (; v != 0; v &= v - 1) count++;
            return count;
        }
    }

    public struct DamageNews
    {
        /// <summary>How hard it was hit, 0..1, as CarDamage has it.</summary>
        public float severity;
        /// <summary>How much more of the windshield went.</summary>
        public float glass;
        public bool wheelOff, sprung, torn, repaired;
    }

    /// <summary>
    /// Notices something being stopped or thrown by how it moves, for machines that only see where it is. It compares
    /// two short stretches of time, as the position of a network copy comes in jerks.
    /// </summary>
    public sealed class JoltWatch
    {
        const int Kept = 64;
        const float Stretch = 0.07f, Normal = 1.2f, MostSpeed = 90f, Rest = 0.3f;
        readonly Vector3[] at = new Vector3[Kept];
        readonly float[] when = new float[Kept];
        int count, next;
        float clock, quietUntil, rising;

        public void Reset()
        {
            count = 0;
            rising = 0f;
        }

        /// <summary>The change in speed of a knock that has just been felt, in m/s, or 0.</summary>
        public float Step(float dt, Vector3 position)
        {
            if (!(dt > 0f)) return 0f;
            if (clock > 1000f) { clock = quietUntil = 0f; Reset(); } // before it gets too big to count hundredths
            clock += dt;
            int last = (next + Kept - 1) % Kept;
            if (count > 0 && clock - when[last] < 0.004f) return 0f; // at a very high frame rate it would run out of room
            // Moved by something other than driving, such as being put back on the road.
            if (count > 0 && !(Vector3.Distance(position, at[last]) < MostSpeed * (clock - when[last]) + 0.5f)) Reset();
            at[next] = position;
            when[next] = clock;
            next = (next + 1) % Kept;
            count = Math.Min(count + 1, Kept);

            if (!Before(clock - Stretch, out var middle, out float t1) || !Before(t1 - Stretch, out var first, out float t0)) return 0f;
            float change = ((position - middle) / (clock - t1) - (middle - first) / (t1 - t0)).Length() - Normal; // braking and falling aren't knocks
            if (clock < quietUntil) return 0f;
            if (change > rising) { rising = change; return 0f; } // still being felt
            float jolt = rising;
            rising = 0f;
            if (jolt <= 0.5f) return 0f;
            quietUntil = clock + Rest;
            return jolt + Normal;
        }

        bool Before(float time, out Vector3 position, out float t)
        {
            for (int back = 2; back <= count; back++)
            {
                int i = (next + Kept - back) % Kept;
                if (when[i] > time) continue;
                position = at[i];
                t = when[i];
                return true;
            }
            position = default;
            t = 0f;
            return false;
        }
    }

    /// <summary>Sums for how loud things on a car are. Placeholder numbers, never listened to in the game.</summary>
    public static class CarNoise
    {
        /// <summary>
        /// How bad the engine sounds, 0..1. Nothing in the rules breaks an engine, so it goes by what a crash into it
        /// does: the bonnet, the steering, the front axle and how battered the car is altogether.
        /// </summary>
        public static float EngineWear(CarDamageState d)
        {
            float loose = 0f;
            for (int i = 0; i < CarDamageState.WheelCount; i++) loose += d.wheelDetached[i] ? 1f : d.wheelLoose[i];
            float wear = Math.Abs(d.axleBend) * 0.3f + Math.Abs(d.steeringJam) * 0.35f + d.windshield * 0.2f + d.brakeFade * 0.15f + loose * 0.1f;
            if ((d.loosePanels & CarPanels.Bonnet) != 0) wear += 0.25f;
            return EngineSound.Clean(wear);
        }

        /// <summary>How much of the body is hanging off, 0..1.</summary>
        public static float Looseness(CarDamageState d)
        {
            float loose = 0f;
            for (int bits = (int)(d.loosePanels & ~d.tornPanels); bits != 0; bits &= bits - 1) loose += 0.2f;
            for (int i = 0; i < CarDamageState.WheelCount; i++) if (!d.wheelDetached[i]) loose += d.wheelLoose[i] * 0.12f;
            return EngineSound.Clean(loose + d.windshield * 0.1f);
        }

        public static SoundId Rolling(Surface surface, bool icy)
        {
            if (surface == Surface.Scree || surface == Surface.Cliff) return SoundId.RollScree;
            if (icy) return SoundId.RollIce;
            return surface == Surface.Trail ? SoundId.RollGravel : SoundId.RollGrass;
        }

        public static SoundId Sliding(Surface surface, bool icy)
        {
            if (surface == Surface.Scree || surface == Surface.Cliff) return SoundId.SlideGravel;
            if (icy) return SoundId.SlideIce;
            return surface == Surface.Trail ? SoundId.SlideGravel : SoundId.SlideGrass;
        }

        /// <param name="onGround">Share of its wheels on the ground.</param>
        public static float RollLoudness(float speed, float onGround) => 0.4f * EngineSound.Clean(speed / 22f) * EngineSound.Clean(onGround);

        /// <summary>From where a car starts to slide, the same as its rumble.</summary>
        public static float SlideLoudness(float sideways, float onGround) => 0.6f * EngineSound.Clean((sideways - 1.5f) / 7f) * EngineSound.Clean(onGround);

        /// <summary>Bare hubs on the ground, or the roof.</summary>
        public static float GrindLoudness(float speed, int wheelsGone, bool onGround, bool onItsRoof)
        {
            if (speed < 0.7f || !(onGround && wheelsGone > 0 || onItsRoof)) return 0f;
            return EngineSound.Clean((speed - 0.5f) / 14f + 0.12f) * (onItsRoof ? 0.7f : 0.45f + 0.15f * wheelsGone);
        }

        /// <summary>A suspension that is pushed in fast, m/s. A loose wheel knocks at much less.</summary>
        public static float KnockLoudness(float speed, float looseness) => 0.7f * EngineSound.Clean((speed - 1.6f + 1.1f * looseness) / 4f);

        /// <summary>From nothing to the loudest crash there is, as the change in speed in m/s.</summary>
        public static float CrashLoudness(float changeInSpeed) => (float)Math.Sqrt(EngineSound.Clean((changeInSpeed - 0.8f) / 14f));

        /// <summary>What a severity from CarDamage is in m/s, at its own limits of 4 and 16.</summary>
        public static float SpeedOf(float severity, float damageMultiplier) =>
            severity > 0f ? 4f + 12f * EngineSound.Clean(severity / Math.Max(0.1f, damageMultiplier)) : 0f;

        /// <summary>Cargo by its catalogue id. Anything new sounds like a wooden box until it is given a line here.</summary>
        /// <param name="uncrated">Only the animal is left.</param>
        public static CargoStuff StuffOf(string cargo, bool uncrated = false)
        {
            if (uncrated) return CargoStuff.Soft;
            switch (cargo)
            {
                case "fridge": return CargoStuff.Metal;
                case "china": return CargoStuff.China;
                case "piano": return CargoStuff.Strings;
                case "sofa":
                case "wedding_cake": return CargoStuff.Soft;
                default: return CargoStuff.Wood;
            }
        }
    }
}
