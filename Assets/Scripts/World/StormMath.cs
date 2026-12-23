using System;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    /// <summary>How the storm moves and closes in. All PLACEHOLDERS, never seen in play. Metres and seconds.</summary>
    [Serializable]
    public class StormConfig
    {
        /// <summary>How far up the trail from the camp's lower edge the storm is when the team sets off.</summary>
        public float headStart = 300f;
        /// <summary>It builds up over this long at the start of each stage, instead of appearing.</summary>
        public float gatherSeconds = 12f;

        // Metres ahead of the storm where each thing starts, and where it is at its full strength. Below zero is inside it.
        public float skyFrom = 350f, skyFull = 40f;
        public float fogFrom = 140f, fogFull = -25f;
        public float snowFrom = 220f, snowFull = 0f;
        public float windFrom = 450f, windFull = 0f;
        /// <summary>The wall of cloud thins out as it reaches you, so that you never see the sheets it is made of.</summary>
        public float wallGone = 15f, wallWhole = 70f;
        /// <summary>It fades into the distance too, before it is so far off that the camera would cut it short.</summary>
        public float wallTooFar = 1300f, wallFar = 950f;

        /// <summary>How far you can see inside it. Far enough to go on driving, if slowly.</summary>
        public float sight = 70f;
        /// <summary>However much other fog there is, the storm never takes the view down below this.</summary>
        public float leastSight = 50f;

        public float warnFrom = 220f, closeFrom = 90f;
    }

    public enum StormWarning : byte { None, Behind, Close, Inside }

    /// <summary>What the storm looks and sounds like from one place, each from 0 to 1. The default is no storm at all.</summary>
    public struct StormEffect
    {
        public float Sky, Fog, Snow, Wind, Wall;
    }

    /// <summary>
    /// Where the storm is and how strong it seems. It follows only from the stage's clock and the mountain, so every
    /// machine works out the same storm, whenever it joined. Free of Unity, so it can be tested.
    /// </summary>
    public static class StormMath
    {
        /// <summary>
        /// Metres along the trail. It gets to the end of the stage exactly when the rules say it has swept it
        /// (RunState.StormSeconds), and waits there, short of the camp.
        /// </summary>
        public static double StationAt(Stage stage, float seconds, float stormSeconds, StormConfig config)
        {
            double t = stormSeconds > 0f ? Math.Max(0, Math.Min(1, seconds / (double)stormSeconds)) : 1;
            return MapNoise.Lerp(stage.StartStation - config.headStart, stage.EndStation, t);
        }

        /// <summary>
        /// How far down the mountain that is. The storm reaches straight across, so this is all there is to its place.
        /// The trail always descends: whoever is behind along the trail is behind here too. Above the top it carries on straight.
        /// </summary>
        public static double ZAt(Trail trail, double station) => station < 0 ? trail.Points[0].Z + station : trail.PointAt(station).Z;

        public static float Gathered(float seconds, StormConfig config) =>
            config.gatherSeconds > 0f ? (float)MapNoise.SmoothStep(seconds / config.gatherSeconds) : 1f;

        /// <param name="ahead">Metres down the mountain from the storm to whoever is looking. Below zero is inside it.</param>
        /// <param name="strength">How much of the storm there is, 0 to 1.</param>
        public static StormEffect Seen(double ahead, float strength, StormConfig c) => strength <= 0f ? default : new StormEffect
        {
            Sky = strength * Ease(ahead, c.skyFrom, c.skyFull),
            Fog = strength * Ease(ahead, c.fogFrom, c.fogFull),
            Snow = strength * Ease(ahead, c.snowFrom, c.snowFull),
            Wind = strength * Ease(ahead, c.windFrom, c.windFull),
            Wall = strength * Ease(ahead, c.wallGone, c.wallWhole) * Ease(ahead, c.wallTooFar, c.wallFar),
        };

        static float Ease(double at, float none, float full) => (float)MapNoise.SmoothStep((at - none) / (full - none));

        public static StormWarning Warning(double ahead, float strength, StormConfig c)
        {
            if (strength < 0.5f || ahead > c.warnFrom) return StormWarning.None;
            return ahead > c.closeFrom ? StormWarning.Behind : ahead > 0 ? StormWarning.Close : StormWarning.Inside;
        }

        /// <summary>Tens of metres, so that the text isn't a blur and is only made again now and then.</summary>
        public static int Rounded(double ahead) => Math.Max(10, (int)Math.Ceiling(ahead / 10) * 10);

        /// <summary>The warning in words, or null for none. Says nothing of what the storm does, as that is undecided.</summary>
        public static string Text(StormWarning warning, int metres)
        {
            switch (warning)
            {
                case StormWarning.None: return null;
                case StormWarning.Behind: return $"The storm is {metres} m behind you";
                case StormWarning.Close: return $"The storm is right behind you! {metres} m";
                case StormWarning.Inside: return "You are in the storm";
                default: throw new ArgumentOutOfRangeException(nameof(warning));
            }
        }
    }

    /// <summary>
    /// The storm as one machine shows it. It hides the small hops a client's clock makes when the host corrects it, and
    /// fades the storm out and in when it has to be somewhere else, such as at the start of the next stage.
    /// </summary>
    public struct StormView
    {
        const float FadeSeconds = 3f, HopsPerSecond = 2f;
        const double TooFarToSlide = 60;

        /// <summary>Metres along the trail.</summary>
        public double Station { get; private set; }
        /// <summary>0 is no storm, and then nothing of it may be left.</summary>
        public float Strength { get; private set; }

        public void Step(bool blowing, double station, float strength, float dt)
        {
            float change = dt / FadeSeconds;
            if (Strength <= 0f) Station = station;
            bool elsewhere = Math.Abs(station - Station) > TooFarToSlide;
            float want = blowing && !elsewhere ? strength : 0f;
            Strength = want > Strength ? Math.Min(want, Strength + change) : Math.Max(want, Strength - change);
            if (blowing && !elsewhere) Station += (station - Station) * (1 - Math.Exp(-HopsPerSecond * dt));
        }
    }
}
