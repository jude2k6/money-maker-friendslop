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
