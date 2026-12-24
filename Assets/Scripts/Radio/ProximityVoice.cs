using System;

namespace Downhill.Radio
{
    /// <summary>How far a voice carries. Placeholder numbers.</summary>
    public sealed class ProximityConfig
    {
        /// <summary>Full volume within this, metres.</summary>
        public float fullDistance = 3f;
        /// <summary>Silent beyond this, metres.</summary>
        public float maxDistance = 30f;
        /// <summary>The host sends a little further than can be heard, so someone walking up isn't cut off.</summary>
        public float sendMargin = 5f;
    }

    /// <summary>How one listener hears one speaker. Never both, so nothing is heard twice.</summary>
    public enum VoiceRoute : byte
    {
        None,
        /// <summary>Out of the CB in the listener's car.</summary>
        Radio,
        /// <summary>From where the speaker is, fading with distance.</summary>
        Nearby,
    }

    /// <summary>
    /// How many voice packets the host passes on for one speaker. Talking makes 25 a second, and a hitch can bring a
    /// second or two of them at once, so only a broken or tampered with game ever meets this.
    /// </summary>
    public sealed class VoiceLimit
    {
        public const double PerSecond = 60, AtOnce = 60;

        double left = AtOnce, last = double.NegativeInfinity;

        /// <summary>Whether to pass one on now. Counts it if so.</summary>
        public bool Allows(double time)
        {
            left = Math.Min(AtOnce, left + Math.Max(0, time - last) * PerSecond);
            last = time;
            if (left < 1) return false;
            left--;
            return true;
        }
    }

    /// <summary>
    /// Who hears whom, and how loud. Drivers hear each other over the CB only. Anyone on foot, speaking or
    /// listening, goes by distance instead: there is no CB out of the car. A passenger inside has the car's CB, and one
    /// on the roof doesn't. People on the same car just hear each other.
    /// </summary>
    public static class VoiceRules
    {
        public static readonly ProximityConfig Config = new ProximityConfig();

        /// <param name="keyed">The speaker is holding the talk button, which in a car keys the CB.</param>
        /// <param name="sameCar">They are both in or on one car, so they are heard whether or not the CB is keyed.</param>
        public static VoiceRoute Route(bool keyed, bool speakerOnFoot, bool listenerOnFoot, float distance, ProximityConfig config, bool sameCar = false)
        {
            if (sameCar) return VoiceRoute.Nearby;
            if (!speakerOnFoot && !listenerOnFoot) return keyed ? VoiceRoute.Radio : VoiceRoute.None;
            return distance <= config.maxDistance + config.sendMargin ? VoiceRoute.Nearby : VoiceRoute.None;
        }

        /// <summary>Loudness from 1 up close to 0 out of earshot.</summary>
        public static float Loudness(float distance, ProximityConfig config)
        {
            if (distance <= config.fullDistance) return 1f;
            if (!(distance < config.maxDistance)) return 0f; // NaN too
            float left = (config.maxDistance - distance) / (config.maxDistance - config.fullDistance);
            return left * left; // drops quickly at first, as voices seem to
        }

        /// <param name="right">How far the speaker is to the camera's right, metres.</param>
        /// <param name="ahead">How far in front of the camera, metres. Behind sounds the same as in front.</param>
        public static void Stereo(float loudness, float right, float ahead, out float leftGain, out float rightGain)
        {
            float flat = (float)Math.Sqrt(right * right + ahead * ahead);
            float pan = flat > 0.5f ? 0.8f * right / flat : 0f; // never wholly in one ear
            leftGain = loudness * Math.Min(1f, 1f - pan);
            rightGain = loudness * Math.Min(1f, 1f + pan);
        }
    }
}
