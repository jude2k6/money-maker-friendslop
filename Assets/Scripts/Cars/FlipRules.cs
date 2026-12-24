using System;

namespace Downhill.Cars
{
    /// <summary>When a driver may flip their car upright. ALL PLACEHOLDERS, never playtested.</summary>
    public sealed class FlipConfig
    {
        /// <summary>A car whose up points less up than this has tipped over. 0.5 is a lean of 60 degrees.</summary>
        public float tippedUp = 0.5f;
        /// <summary>It is stuck too if no more wheels than this have touched the ground for this long, seconds.</summary>
        public int fewWheels = 2;
        public float fewWheelsFor = 2f;
        /// <summary>No flipping at this speed or over, m/s, or it would cancel crashes.</summary>
        public float mostSpeed = 3f;
        /// <summary>Seconds between flips.</summary>
        public float cooldown = 5f;
        /// <summary>How far up it is put, metres.</summary>
        public float lift = 0.8f;
    }

    public enum FlipAnswer { Ok, NotTipped, TooFast, TooSoon }

    /// <summary>
    /// Decides whether one car may be flipped. The host's copy decides, and a client keeps one from what it can see, to
    /// tell its driver. A press that isn't allowed does nothing and says nothing, as it may be the start of holding the button
    /// to get unstuck. Plain C#, so it is tested.
    /// </summary>
    public sealed class FlipRules
    {
        public static readonly FlipConfig Config = new FlipConfig();

        readonly FlipConfig config;
        float fewFor;

        /// <summary>Seconds until the next flip.</summary>
        public float Wait { get; private set; }

        public FlipRules(FlipConfig config = null) => this.config = config ?? Config;

        public void Tick(int wheelsDown, float dt)
        {
            fewFor = wheelsDown <= config.fewWheels ? fewFor + dt : 0f;
            Wait = Math.Max(0f, Wait - dt);
        }

        /// <param name="up">The y of the car's up, 1 when level.</param>
        /// <param name="speed">In any direction, m/s.</param>
        public FlipAnswer Ask(float up, float speed)
        {
            if (!(up < config.tippedUp) && fewFor < config.fewWheelsFor) return FlipAnswer.NotTipped;
            if (!(speed < config.mostSpeed)) return FlipAnswer.TooFast;
            return Wait > 0f ? FlipAnswer.TooSoon : FlipAnswer.Ok;
        }

        /// <summary>The car has just been put upright by its driver.</summary>
        public void Flipped()
        {
            Wait = config.cooldown;
            fewFor = 0f;
        }
    }
}
