using System;

namespace Downhill.World
{
    /// <summary>
    /// One rockslide's timing. Someone coming down the trail sets it off: the rocks tremble, then go one after another,
    /// and reach the trail about when a car at a normal speed does. Placeholder numbers. Plain C#.
    /// </summary>
    public sealed class SlideClock
    {
        public const double NoticeFrom = 85, NoticeTo = 25; // metres up the trail from where the rocks cross
        public const double Tremble = 1.4, Between = 0.35, Rest = 60;
        public const float RollSpeed = 7f;                  // m/s they start down with

        public enum Phase { Waiting, Trembling, Falling, Resting }
        public Phase Now { get; private set; }
        /// <summary>How many rocks are on their way.</summary>
        public int Released { get; private set; }
        double clock;

        public static bool Notices(double slideStation, double station) =>
            station > slideStation - NoticeFrom && station < slideStation - NoticeTo;

        public void Step(double dt, int rocks, bool someoneComing)
        {
            clock += dt;
            if (Now == Phase.Waiting && someoneComing) Go(Phase.Trembling);
            else if (Now == Phase.Trembling && clock >= Tremble) Go(Phase.Falling);
            else if (Now == Phase.Resting && clock >= Rest) Go(Phase.Waiting);
            if (Now != Phase.Falling) return;
            Released = Math.Min(rocks, 1 + (int)(clock / Between));
            if (Released == rocks) Go(Phase.Resting);
        }

        void Go(Phase next)
        {
            Now = next;
            clock = 0;
            if (next == Phase.Trembling) Released = 0;
        }
    }
}
