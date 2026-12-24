namespace Downhill.Rules.Run
{
    /// <summary>
    /// Notices on the host when a player's controls stop arriving, so that someone who drops out doesn't keep their
    /// foot down until the connection times out, which takes up to 30 seconds.
    /// </summary>
    public sealed class InputWatch
    {
        /// <summary>Seconds without a message before the host lets go of the controls for them.</summary>
        public const float Timeout = 0.5f;
        /// <summary>
        /// Players send what they hold at least this often, in seconds. Nine in a row have to be lost before a held
        /// key is let go. Steady lag makes no difference, as it delays them all alike.
        /// </summary>
        public const float ResendEvery = 0.05f;

        /// <summary>
        /// Whether to send the pedals and wheel now. A change goes at once, but at most about 60 a second: a stick or a wheel
        /// changes every frame, and the host can't use more, however many frames a second a player gets.
        /// </summary>
        public static bool ShouldSend(bool changed, float sinceLast) => sinceLast >= ResendEvery || changed && sinceLast >= 0.015f;

        float last;
        bool holding;

        public void Heard(float now)
        {
            last = now;
            holding = true;
        }

        /// <summary>True once each time the messages stop.</summary>
        public bool WentQuiet(float now)
        {
            if (!holding || now - last < Timeout) return false;
            holding = false;
            return true;
        }
    }
}
