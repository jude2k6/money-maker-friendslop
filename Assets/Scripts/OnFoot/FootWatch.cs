using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Works out when a foot comes down from how far through the walk somebody is. Jumps and landings aren't its business:
    /// WalkerMotion finds those, for the pose and the sounds alike, so that the two always agree.
    /// Free of Unity, so it is tested. Tick it once a frame. Placeholder numbers, never playtested.
    /// </summary>
    public sealed class FootWatch
    {
        const float StepPace = 0.5f, QuietAfterLanding = 0.15f; // m/s and seconds

        float sinceLanding;
        int foot = -1; // the one last put down, or -1 before it is known

        /// <summary>Starts again, without a step until a foot has changed.</summary>
        public void Reset()
        {
            foot = -1;
            sinceLanding = 0f;
        }

        /// <param name="phase">Through the walk, 0 to 1, as PlayerPose.Walk has it: a foot lands at 0 and at a half.</param>
        /// <param name="pace">Metres a second, over whatever they stand on.</param>
        /// <param name="airborne">Their feet are off the ground.</param>
        /// <param name="landed">They have just come down, which makes a sound of its own.</param>
        /// <returns>A foot has just come down.</returns>
        public bool Tick(float dt, float phase, float pace, bool airborne, bool landed)
        {
            if (!(dt > 0f)) return false;
            sinceLanding = landed ? 0f : sinceLanding + dt;
            int now = phase - (float)Math.Floor(phase) < 0.5f ? 0 : 1;
            bool swapped = foot >= 0 && now != foot;
            foot = now;
            return swapped && !airborne && pace > StepPace && sinceLanding > QuietAfterLanding;
        }
    }
}
