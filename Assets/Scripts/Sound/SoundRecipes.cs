using System;
using Downhill.Rules;

namespace Downhill.Sound
{
    /// <summary>Every sound made here. The loops come first, up to <see cref="SoundRecipes.LastLoop"/>.</summary>
    public enum SoundId
    {
        // An engine is two loops, mixed by how hard it is working. In LoanerBody order after the player's own.
        EngineOwn, EngineMilkFloat, EngineGolfCart, EngineHearse,
        StrainOwn, StrainMilkFloat, StrainGolfCart, StrainHearse,
        HornOwn, HornMilkFloat, HornGolfCart, HornHearse,
        Clatter, Steam,
        RollGravel, RollGrass, RollScree, RollIce,
        SlideGravel, SlideGrass, SlideIce,
        Grind, LooseMetal, RopeCreak,
        // Cargo sounds are in CargoStuff order, three times over.
        RattleWood, RattleMetal, RattleChina, RattleStrings, RattleSoft,

        ThumpWood, ThumpMetal, ThumpChina, ThumpStrings, ThumpSoft,
        BreakWood, BreakMetal, BreakChina, BreakStrings, BreakSoft,
        Starter, Stall, Backfire, HornDies,
        Knock, CrashLight, CrashHeavy, Glass, PanelBang, WheelOff, RopeSnap,
        StepDirt, StepGrass, StepScree, StepIce, StepHard, JumpScuff, LandThud,
        Ping, Phrase,
    }

    /// <summary>What cargo sounds as if it is made of.</summary>
    public enum CargoStuff { Wood, Metal, China, Strings, Soft }

    /// <summary>
    /// How each sound is made. There are no recordings, so they are worked out once, when the game starts, away from
    /// the main thread. Always the same samples, on every machine. Free of Unity, so it is tested.
    /// </summary>
    public static class SoundRecipes
    {
        public const int Rate = 22050;
        public const SoundId LastLoop = SoundId.RattleSoft;
        public static readonly int Count = Enum.GetValues(typeof(SoundId)).Length;

        public static bool Loops(SoundId id) => id <= LastLoop;

        public static float[] Make(SoundId id) => Loops(id) ? Synth.FinishLoop(Raw(id)) : Synth.FinishShot(Raw(id), Rate);

        static float[] Raw(SoundId id)
        {
            switch (id)
            {
                case SoundId.EngineOwn: return Engine(56, OwnFiring, OwnBody, 0.25f, 0f);
                case SoundId.StrainOwn: return Engine(56, OwnFiring, OwnBody, 0.7f, 3f);
                case SoundId.EngineMilkFloat: return Electric(false);
                case SoundId.StrainMilkFloat: return Electric(true);
                case SoundId.EngineGolfCart: return Engine(34, GolfFiring, GolfBody, 0.2f, 0f);
                case SoundId.StrainGolfCart: return Engine(34, GolfFiring, GolfBody, 0.5f, 2.5f);
                case SoundId.EngineHearse: return Engine(48, HearseFiring, HearseBody, 0.12f, 0f);
                case SoundId.StrainHearse: return Engine(48, HearseFiring, HearseBody, 0.4f, 2.5f);
                case SoundId.HornOwn: return Reeds(0.9, 392, 415); // two notes that don't quite agree
                case SoundId.HornMilkFloat: return MilkBell();
                case SoundId.HornGolfCart: return BulbHorn();
                case SoundId.HornHearse: return Organ();
                case SoundId.Clatter: return Engine(40, ClatterFiring, ClatterBody, 0.1f, 0f);
                case SoundId.Steam: return Steam();
                case SoundId.RollGravel: return Ground(300, 1800, 260, 800, 3200, 0.002f, 0.004f, 0.8f, 11);
                case SoundId.RollGrass: return Ground(700, 2600, 30, 500, 1200, 0.002f, 0.005f, 0.15f, 12);
                case SoundId.RollScree: return Ground(120, 900, 90, 250, 1400, 0.006f, 0.02f, 1.2f, 13);
                case SoundId.RollIce: return Ground(2600, 6000, 24, 2400, 4200, 0.01f, 0.03f, 0.25f, 14);
                case SoundId.SlideGravel: return Ground(500, 3500, 420, 700, 2600, 0.003f, 0.006f, 0.9f, 15);
                case SoundId.SlideGrass: return Ground(250, 1300, 60, 300, 700, 0.004f, 0.01f, 0.4f, 16);
                case SoundId.SlideIce: return IceSqueal();
                case SoundId.Grind: return Grind();
                case SoundId.LooseMetal: return Rattle(34, 380, 2400, 0.012f, 0.05f, 21);
                case SoundId.RopeCreak: return Creak();
                case SoundId.RattleWood: return Rattle(26, 180, 620, 0.01f, 0.025f, 22);
                case SoundId.RattleMetal: return Rattle(18, 260, 1500, 0.03f, 0.09f, 23);
                case SoundId.RattleChina: return Rattle(44, 1900, 5200, 0.02f, 0.07f, 24);
                case SoundId.RattleStrings: return Rattle(20, 98, 880, 0.12f, 0.3f, 25);
                case SoundId.RattleSoft: return Rattle(14, 90, 210, 0.02f, 0.05f, 26);

                case SoundId.ThumpWood: return Hit(0.35f, 150, 0.05f, 0.35f, 2, 220, 700, 0.02f, 31);
                case SoundId.ThumpMetal: return Hit(0.8f, 120, 0.05f, 0.25f, 7, 240, 1700, 0.12f, 32);
                case SoundId.ThumpChina: return Hit(0.45f, 170, 0.03f, 0.15f, 9, 1700, 4800, 0.05f, 33);
                case SoundId.ThumpStrings: return Hit(1.6f, 90, 0.07f, 0.2f, 14, 82, 700, 0.4f, 34);
                case SoundId.ThumpSoft: return Hit(0.3f, 75, 0.06f, 0.3f, 1, 110, 160, 0.03f, 35);
                case SoundId.BreakWood: return Hit(0.8f, 130, 0.05f, 0.8f, 26, 300, 1500, 0.015f, 36);
                case SoundId.BreakMetal: return Hit(1.2f, 95, 0.07f, 0.6f, 18, 190, 2600, 0.16f, 37);
                case SoundId.BreakChina: return Hit(1.1f, 160, 0.02f, 0.5f, 60, 2100, 7000, 0.05f, 38);
                case SoundId.BreakStrings: return Hit(2.6f, 65, 0.12f, 0.45f, 44, 55, 1500, 0.6f, 39);
                case SoundId.BreakSoft: return Splat();
                case SoundId.Starter: return Starter();
                case SoundId.Stall: return Stall();
                case SoundId.Backfire: return Hit(0.5f, 70, 0.06f, 1f, 0, 1, 1, 0.01f, 40);
                case SoundId.HornDies: return HornDies();
                case SoundId.Knock: return Hit(0.25f, 85, 0.035f, 0.25f, 3, 300, 900, 0.015f, 41);
                case SoundId.CrashLight: return Hit(0.7f, 90, 0.05f, 0.7f, 10, 280, 1700, 0.05f, 42);
                case SoundId.CrashHeavy: return Hit(1.7f, 48, 0.13f, 1f, 38, 170, 2600, 0.1f, 43);
                case SoundId.Glass: return Hit(1.3f, 900, 0.01f, 0.5f, 90, 2600, 8500, 0.045f, 44);
                case SoundId.PanelBang: return Hit(0.55f, 140, 0.04f, 0.4f, 9, 310, 1500, 0.07f, 45);
                case SoundId.WheelOff: return Spring();
                case SoundId.RopeSnap: return Snap();
                case SoundId.StepDirt: return Hit(0.16f, 95, 0.016f, 0.45f, 4, 500, 1600, 0.004f, 61);
                case SoundId.StepGrass: return Brush(0.2f, 500, 2400, 0.35f, 62);
                case SoundId.StepScree: return Hit(0.26f, 110, 0.012f, 0.4f, 16, 700, 2600, 0.006f, 63);
                case SoundId.StepIce: return Brush(0.22f, 1500, 5200, 0.9f, 64);
                case SoundId.StepHard: return Hit(0.14f, 210, 0.014f, 0.2f, 2, 320, 800, 0.012f, 65);
                case SoundId.JumpScuff: return Brush(0.18f, 300, 1500, 0.2f, 66);
                case SoundId.LandThud: return Hit(0.32f, 62, 0.05f, 0.3f, 3, 200, 600, 0.01f, 67);
                case SoundId.Ping: return Blip((880, 0f), (1320, 0.07f));
                case SoundId.Phrase: return Blip((660, 0f), (660, 0.09f), (880, 0.16f));
                default: throw new ArgumentOutOfRangeException(nameof(id), id, "There is no recipe for it.");
            }
        }

        /// <summary>The loudest sample still to come, from each sixteenth of the way through. For adding up what is playing.</summary>
        public static float[] PeaksLeft(float[] sound)
        {
            var peaks = new float[PeakSteps];
            for (int i = 0; i < sound.Length; i++)
            {
                int step = (int)((long)i * PeakSteps / sound.Length);
                peaks[step] = Math.Max(peaks[step], Math.Abs(sound[i]));
            }
            for (int i = PeakSteps - 2; i >= 0; i--) peaks[i] = Math.Max(peaks[i], peaks[i + 1]);
            return peaks;
        }

        public const int PeakSteps = 16;

        // ---------- Engines ----------

        // How hard each cylinder fires in turn. Uneven is what makes an engine sound old.
        static readonly float[] OwnFiring = { 1f, 0.8f, 0.5f, 0.9f }, GolfFiring = { 1f, 0.85f },
            HearseFiring = { 1f, 0.6f, 0.9f, 0.5f, 1f, 0.75f, 0.55f, 0.85f }, ClatterFiring = { 1f, 0.2f, 0.6f, 0.2f };
        // What the exhaust and body ring at with each one: pitch, decay and loudness.
        static readonly (float pitch, float decay, float loud)[]
            OwnBody = { (88f, 0.022f, 1f), (205f, 0.012f, 0.6f), (470f, 0.006f, 0.35f) },
            GolfBody = { (240f, 0.014f, 1f), (610f, 0.008f, 0.7f), (1350f, 0.004f, 0.4f) },
            HearseBody = { (52f, 0.04f, 1f), (108f, 0.025f, 0.7f), (165f, 0.015f, 0.3f) },
            ClatterBody = { (1350f, 0.005f, 1f), (2300f, 0.004f, 0.7f), (420f, 0.008f, 0.4f) };

        /// <summary>Two seconds of firing at idling speed. Playing it faster is what revs it.</summary>
        static float[] Engine(int firings, float[] cylinders, (float pitch, float decay, float loud)[] body, float hoarse, float drive)
        {
            var sound = new float[Rate * 2];
            var random = new SeededRandom((ulong)(firings * 31 + 7));
            var breath = Synth.LoopedBand(Rate, sound.Length, 200, 2200, firings);
            for (int f = 0; f < firings; f++)
            {
                int at = (int)((long)f * sound.Length / firings);
                float loud = cylinders[f % cylinders.Length] * random.Range(0.85f, 1.1f);
                foreach (var (pitch, decay, share) in body) Synth.Ring(sound, Rate, at, pitch, decay, loud * share, loop: true);
                int puff = Rate / 40;
                for (int i = 0; i < puff; i++)
                {
                    float t = i / (float)puff;
                    int k = (at + i) % sound.Length;
                    sound[k] += breath[k] * hoarse * loud * 4f * t * (1f - t) * (1f - t);
                }
            }
            return drive > 0f ? Synth.Drive(sound, drive) : sound;
        }

        /// <summary>The milk float's motor whines and its gears sing. Whole numbers of waves, so it loops.</summary>
        static float[] Electric(bool strained)
        {
            var sound = new float[Rate * 2];
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)Rate * 2 * Math.PI;
                double s = Math.Sin(190 * t) + 0.5 * Math.Sin(380 * t + Math.Sin(3 * t)) + 0.35 * Math.Sin(1140 * t + 0.6 * Math.Sin(7 * t));
                if (strained) s = Math.Tanh(1.6 * s + 0.9 * Math.Sin(95 * t)) + 0.4 * Math.Sin(1710 * t + Math.Sin(11 * t)) * (0.7 + 0.3 * Math.Sin(8 * t));
                sound[i] = (float)s;
            }
            return sound;
        }

        static float[] Starter()
        {
            // Four laboured turns that speed up, and it catches.
            var sound = new float[(int)(Rate * 0.95f)];
            double turn = 0, whine = 0;
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)Rate;
                turn += 2 * Math.PI * (5 + 5 * t) / Rate;
                whine += 2 * Math.PI * (300 + 90 * Math.Sin(turn) + 80 * t) / Rate;
                sound[i] = (float)(0.6 * Math.Tanh(2 * Math.Sin(whine)) * (0.55 + 0.45 * Math.Sin(turn)));
            }
            Synth.Add(sound, Synth.Band(Rate, sound.Length, 150, 1500, 51), 0.3f);
            return sound;
        }

        static float[] Stall()
        {
            // The last few beats, further and further apart, and a sigh.
            var sound = new float[(int)(Rate * 1.1f)];
            double at = 0;
            for (int i = 0; i < 6; i++)
            {
                foreach (var (pitch, decay, loud) in OwnBody) Synth.Ring(sound, Rate, (int)(at * Rate), pitch * (1 - 0.05 * i), decay * 1.6f, loud * (1f - 0.12f * i), loop: false);
                at += 0.06 + 0.025 * i;
            }
            var sigh = Synth.Band(Rate, sound.Length, 500, 2500, 52);
            for (int i = 0; i < sound.Length; i++) sound[i] += sigh[i] * 0.25f * (float)Math.Exp(-3.0 * i / Rate);
            return sound;
        }

        static float[] Steam()
        {
            var sound = Synth.LoopedBand(Rate, Rate * 2, 2200, 6500, 53);
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)sound.Length * 2 * Math.PI;
                sound[i] *= (float)(0.75 + 0.15 * Math.Sin(3 * t) + 0.1 * Math.Sin(17 * t));
            }
            return sound;
        }

        // ---------- Horns. One second each, and whole numbers of waves ----------

        static float[] Reeds(double rough, params int[] notes)
        {
            var sound = new float[Rate];
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)Rate * 2 * Math.PI, sum = 0;
                foreach (int note in notes)
                    for (int n = 1; n <= 9; n++) sum += Math.Sin(note * n * t) / n * (n % 2 == 1 ? 1 : 0.4);
                sound[i] = (float)Math.Tanh(sum * rough);
            }
            return sound;
        }

        /// <summary>Ding-ding, ding-ding.</summary>
        static float[] MilkBell()
        {
            var sound = new float[Rate];
            for (int strike = 0; strike < 4; strike++)
                foreach (var (part, loud) in new[] { (1.0, 1f), (2.76, 0.5f), (5.4, 0.25f), (1.005, 0.6f) })
                    Synth.Ring(sound, Rate, strike * Rate / 4, 1180 * part * (strike % 2 == 0 ? 1 : 0.84), 0.13f, loud, loop: true);
            return sound;
        }

        /// <summary>A clown's rubber bulb: honk-honk, twice a second.</summary>
        static float[] BulbHorn()
        {
            var sound = new float[Rate];
            int half = Rate / 2;
            double phase = 0;
            for (int i = 0; i < Rate; i++)
            {
                double t = i % half / (double)half; // through this honk
                if (i % half == 0) phase = 0;
                phase += 2 * Math.PI * (330 - 70 * t) / Rate;
                double squeeze = Math.Min(1, t / 0.04) * Math.Max(0, Math.Min(1, (0.72 - t) / 0.12));
                sound[i] = (float)(Math.Tanh(3 * Math.Sin(phase) + 1.5 * Math.Sin(2 * phase)) * squeeze);
            }
            return sound;
        }

        /// <summary>A small funeral: a minor chord on a chapel organ.</summary>
        static float[] Organ()
        {
            var sound = new float[Rate];
            for (int i = 0; i < Rate; i++)
            {
                double t = i / (double)Rate * 2 * Math.PI, sum = 0;
                foreach (int note in new[] { 110, 131, 165, 220 })
                    foreach (var (pipe, loud) in new[] { (1, 1.0), (2, 0.6), (3, 0.3), (4, 0.35), (8, 0.12) }) sum += loud * Math.Sin(note * pipe * t);
                sound[i] = (float)(sum * (0.88 + 0.12 * Math.Sin(6 * t)));
            }
            return sound;
        }

        /// <summary>A stuck horn giving up: it sags and runs out of breath.</summary>
        static float[] HornDies()
        {
            var sound = new float[(int)(Rate * 0.9f)];
            double phase = 0;
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)sound.Length;
                phase += 2 * Math.PI * (390 * Math.Pow(0.28, t) + 14 * Math.Sin(40 * t)) / Rate;
                sound[i] = (float)(Math.Tanh(2.5 * Math.Sin(phase) + Math.Sin(2 * phase)) * (1 - t) * (0.75 + 0.25 * Math.Cos(70 * t * t)));
            }
            return sound;
        }

        // ---------- The road ----------

        static float[] Ground(float from, float to, int stones, float lowest, float highest, float shortest, float longest, float stony, int seed)
        {
            var sound = Synth.LoopedBand(Rate, Rate * 2, from, to, seed);
            Synth.Scatter(sound, Rate, stones, lowest, highest, shortest, longest, stony, seed + 100, loop: true);
            return sound;
        }

        static float[] IceSqueal()
        {
            var sound = Synth.LoopedBand(Rate, Rate * 2, 2500, 7000, 54);
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)Rate * 2 * Math.PI;
                sound[i] = 0.5f * sound[i] + (float)(0.35 * Math.Sin(1310 * t + 9 * Math.Sin(2 * t) + 3 * Math.Sin(5 * t)) * (0.6 + 0.4 * Math.Sin(3 * t + 1)));
            }
            return sound;
        }

        /// <summary>A bare hub or a roof dragged along the ground.</summary>
        static float[] Grind()
        {
            var sound = Synth.LoopedBand(Rate, Rate * 2, 900, 4500, 55);
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)Rate * 2 * Math.PI;
                double metal = Math.Sin(713 * t + 5 * Math.Sin(31 * t)) + 0.7 * Math.Sin(1187 * t + 4 * Math.Sin(43 * t)) + 0.5 * Math.Sin(1979 * t + 3 * Math.Sin(19 * t));
                sound[i] = (float)Math.Tanh(1.2 * sound[i] * (1 + 0.6 * Math.Sin(27 * t)) + 0.55 * metal * (0.7 + 0.3 * Math.Sin(9 * t)));
            }
            return sound;
        }

        static float[] Creak()
        {
            // Fibres letting go one after another, slower and faster.
            var sound = new float[Rate * 2];
            var random = new SeededRandom(56);
            for (int i = 0; i < 46; i++)
            {
                double at = i / 46.0;
                at += 0.06 * Math.Sin(2 * Math.PI * at) + 0.004 * random.Value();
                int start = (int)(at % 1 * sound.Length);
                float loud = (float)(0.55 + 0.45 * Math.Sin(2 * Math.PI * 2 * at));
                Synth.Ring(sound, Rate, start, 330 + 60 * random.Value(), 0.011f, loud, loop: true);
                Synth.Ring(sound, Rate, start, 790 + 90 * random.Value(), 0.006f, loud * 0.6f, loop: true);
            }
            return sound;
        }

        static float[] Rattle(int bits, float lowest, float highest, float shortest, float longest, int seed)
        {
            var sound = new float[Rate * 2];
            Synth.Scatter(sound, Rate, bits, lowest, highest, shortest, longest, 1f, seed, loop: true);
            Synth.Scatter(sound, Rate, bits / 2, lowest, highest, shortest * 0.5f, longest * 0.5f, 0.6f, seed + 200, loop: true);
            return sound;
        }

        // ---------- For the player's own ears ----------

        /// <summary>Short soft notes, as on a glass, each with the second it starts at.</summary>
        static float[] Blip(params (double pitch, float at)[] notes)
        {
            var sound = new float[(int)(Rate * (notes[notes.Length - 1].at + 0.35f))];
            foreach (var (pitch, at) in notes)
            {
                Synth.Ring(sound, Rate, (int)(at * Rate), pitch, 0.06f, 1f, loop: false);
                Synth.Ring(sound, Rate, (int)(at * Rate), pitch * 2.76, 0.02f, 0.25f, loop: false);
            }
            return sound;
        }

        // ---------- Hits ----------

        /// <summary>A thud that falls in pitch, a burst of noise, and bits that ring or scatter after it.</summary>
        static float[] Hit(float seconds, float thud, float thudDecay, float crunch, int bits, float lowest, float highest, float ring, int seed)
        {
            var sound = new float[(int)(Rate * seconds)];
            var noise = Synth.Band(Rate, sound.Length, 120, Math.Min(6000f, Math.Max(1200f, highest)), seed);
            double phase = 0;
            for (int i = 0; i < sound.Length; i++)
            {
                float t = i / (float)Rate;
                phase += 2 * Math.PI * thud * (1 + 0.9 * Math.Exp(-t * 40)) / Rate;
                sound[i] = (float)(Math.Sin(phase) * Math.Exp(-t / thudDecay) + noise[i] * crunch * Math.Exp(-t / (seconds * 0.13)));
            }
            if (bits > 0) Synth.Scatter(sound, Rate, bits, lowest, highest, ring * 0.5f, ring, 0.55f, seed + 300, loop: false);
            return sound;
        }

        /// <summary>A soft push into grass or snow: it swells and dies away, and crunches as it goes.</summary>
        static float[] Brush(float seconds, float from, float to, float crunch, int seed)
        {
            var sound = Synth.Band(Rate, (int)(Rate * seconds), from, to, seed);
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)sound.Length;
                sound[i] *= (float)(Math.Sin(Math.PI * Math.Pow(t, 0.4)) * (1 - 0.5 * t));
            }
            Synth.Scatter(sound, Rate, 14, from, to, 0.001f, 0.003f, crunch, seed + 300, loop: false);
            return sound;
        }

        static float[] Splat()
        {
            var sound = Hit(0.7f, 70, 0.05f, 0.5f, 0, 1, 1, 0.01f, 57);
            var random = new SeededRandom(58);
            for (int i = 0; i < 14; i++) // blobs, each rising as it lets go
                Synth.Ring(sound, Rate, (int)(random.Value() * random.Value() * 0.4f * Rate), random.Range(160f, 520f), 0.02f, random.Range(0.2f, 0.6f), loop: false);
            return sound;
        }

        static float[] Spring()
        {
            var sound = Hit(1.1f, 110, 0.06f, 0.6f, 5, 300, 1200, 0.1f, 59);
            double phase = 0;
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)Rate;
                phase += 2 * Math.PI * (230 + 90 * Math.Sin(2 * Math.PI * 11 * t) * Math.Exp(-2 * t)) / Rate;
                sound[i] += (float)(0.6 * Math.Sin(phase) * Math.Exp(-t * 4));
            }
            return sound;
        }

        static float[] Snap()
        {
            var sound = Hit(0.8f, 190, 0.02f, 1f, 0, 1, 1, 0.01f, 60);
            double phase = 0;
            for (int i = 0; i < sound.Length; i++) // the end whipping back
            {
                double t = i / (double)Rate;
                phase += 2 * Math.PI * (160 + 900 * Math.Exp(-t * 9)) / Rate;
                sound[i] += (float)(0.7 * Math.Tanh(2 * Math.Sin(phase)) * Math.Exp(-t * 7));
            }
            return sound;
        }
    }
}
