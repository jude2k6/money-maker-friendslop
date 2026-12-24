using Downhill.Animation;

namespace Downhill.OnFoot
{
    /// <summary>
    /// What a player has just done or is busy with, so that everyone sees them do it. The host starts it with
    /// PlayerWalker.Act and sends <see cref="Packed"/>: which move, and a number that goes up with every change, so the
    /// same one twice over is seen twice. There is one of these per player, for every move that WalkerPoser can show.
    /// </summary>
    public sealed class ActionState
    {
        public PlayerMove Current { get; private set; }
        public byte Serial { get; private set; }

        bool heard;

        /// <summary>On the host. None ends one that goes on until it is told to stop.</summary>
        public void Start(PlayerMove move)
        {
            Current = move;
            Serial++;
        }

        public ushort Packed => (ushort)((byte)Current | Serial << 8);

        /// <summary>
        /// Network clients: take on what the host says. True if they have only now started it. The first thing heard is what
        /// they did before this machine was looking, so it isn't shown.
        /// </summary>
        public bool Show(ushort packed)
        {
            bool started = heard && packed != Packed;
            heard = true;
            Current = (PlayerMove)(packed & 0xff);
            Serial = (byte)(packed >> 8);
            return started;
        }
    }
}
