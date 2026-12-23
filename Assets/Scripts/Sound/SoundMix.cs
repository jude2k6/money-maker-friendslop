using System;
using System.Collections.Generic;

namespace Downhill.Sound
{
    /// <summary>How everything is mixed. Placeholder numbers, never listened to in the game.</summary>
    public sealed class MixConfig
    {
        /// <summary>
        /// Loops and one-off sounds that may play at once. Unity plays 32 of anything, and the CB, voices, storm, rockets,
        /// truck and rocks need the rest.
        /// </summary>
        public int mostLoops = 14, mostShots = 8;
        /// <summary>The most that all of them can add up to, where 1 is as loud as a speaker goes. The rest is for voices.</summary>
        public float headroom = 0.85f;
        /// <summary>What is left of everything else while somebody can be heard talking.</summary>
        public float underVoices = 0.25f;
        /// <summary>How fast it makes way for a voice and comes back afterwards, share of the way per second.</summary>
        public float makeWay = 14f, comeBack = 2.5f;
        /// <summary>How fast a loop's volume changes, share of the way per second. Slow enough not to click, and fast enough for an engine to miss a beat.</summary>
        public float glide = 30f;
        /// <summary>Quieter than this isn't worth playing.</summary>
        public float audible = 0.004f;
    }

    /// <summary>One loop as the mix sees it.</summary>
    public sealed class MixLine
    {
        /// <summary>How loud it should be, after distance and settings, 0..1.</summary>
        public float wanted;
        /// <summary>What it is worth when there are too many. A horn matters more than a rattle.</summary>
        public float importance = 1f;
        /// <summary>Fades out while this is set, so that another clip can take its place.</summary>
        public bool changing;

        /// <summary>How loud it is, before the whole mix is turned down.</summary>
        public float Gain { get; internal set; }
        /// <summary>It got one of the places.</summary>
        public bool Chosen { get; internal set; }
        /// <summary>It can be stopped without a click.</summary>
        public bool Silent => Gain <= 0f;
    }

    /// <summary>
    /// Decides which loops play and how loud, so that there is never too much at once, nothing distorts and voices
    /// stay clear. Free of Unity, so it is tested. Makes no garbage.
    /// </summary>
    public sealed class SoundMix
    {
        readonly MixConfig config;
        readonly MixLine[] best;
        readonly float[] scores;
        float duck = 1f, press = 1f;

        public SoundMix(MixConfig config)
        {
            this.config = config;
            best = new MixLine[config.mostLoops];
            scores = new float[config.mostLoops];
        }

        /// <summary>What to turn every loop and one-off sound down by.</summary>
        public float Master => duck * press;
        /// <summary>The same, only for making way for voices. For sounds that aren't in this mix.</summary>
        public float Duck => duck;

        /// <param name="shots">What the one-off sounds playing now could add up to.</param>
        public void Step(float dt, List<MixLine> lines, float shots, bool voices)
        {
            Choose(lines);
            float ease = 1f - (float)Math.Exp(-config.glide * dt), sum = 0f;
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                float target = line.Chosen && !line.changing ? line.wanted : 0f;
                line.Gain += (target - line.Gain) * ease;
                if (target == 0f && line.Gain < config.audible) line.Gain = 0f;
                sum += line.Gain * Synth.Loudest;
            }

            float to = voices ? config.underVoices : 1f;
            duck += (to - duck) * (1f - (float)Math.Exp(-(voices ? config.makeWay : config.comeBack) * dt));
            // Down at once, or a crash would distort, and back up slowly.
            sum += Safe(shots);
            float room = sum > config.headroom ? config.headroom / sum : 1f;
            press = room < press ? room : Math.Min(room, press + dt * 1.5f);
        }

        void Choose(List<MixLine> lines)
        {
            int count = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                line.wanted = Math.Min(1f, Safe(line.wanted));
                bool had = line.Chosen;
                line.Chosen = false;
                if (line.wanted < config.audible) continue;
                float score = Score(line, had);
                int at = count;
                while (at > 0 && scores[at - 1] < score) at--;
                if (at >= best.Length) continue;
                if (count < best.Length) count++;
                for (int k = count - 1; k > at; k--) { best[k] = best[k - 1]; scores[k] = scores[k - 1]; }
                best[at] = line;
                scores[at] = score;
            }
            for (int i = 0; i < count; i++) { best[i].Chosen = true; best[i] = null; }
        }

        // One that is already playing keeps its place unless it is clearly beaten, or two alike would take turns.
        static float Score(MixLine line, bool had) => line.wanted * line.importance * (had ? 1.3f : 1f);

        static float Safe(float v) => v > 0f && !float.IsInfinity(v) ? v : 0f; // NaN fails this too

        /// <summary>
        /// Which place a new one-off sound takes: a free one, or that of the quietest if this is clearly louder.
        /// -1 leaves it out. A level of 0 is free.
        /// </summary>
        public static int PlaceFor(float level, float[] levels)
        {
            int quietest = -1;
            for (int i = 0; i < levels.Length; i++)
            {
                if (levels[i] <= 0f) return i;
                if (quietest < 0 || levels[i] < levels[quietest]) quietest = i;
            }
            return quietest >= 0 && level > levels[quietest] * 1.5f ? quietest : -1;
        }

        /// <summary>1 up to near, and 0 from far. Drops quickly at first, as sounds seem to.</summary>
        public static float Carry(float distance, float near, float far)
        {
            if (distance <= near) return 1f;
            if (!(distance < far)) return 0f; // NaN too
            float left = (far - distance) / (far - near);
            return left * left;
        }
    }
}
