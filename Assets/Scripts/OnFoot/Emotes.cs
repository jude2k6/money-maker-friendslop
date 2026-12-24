using System;
using Downhill.Animation;

namespace Downhill.OnFoot
{
    /// <summary>Why a player who isn't driving can't emote now, and stops if they were. Seated is on a car, and only stops some.</summary>
    [Flags]
    public enum EmoteBlock { None = 0, Moving = 1, Airborne = 2, Limp = 4, Riding = 8, Dragged = 16, Carrying = 32, Seated = 64 }

    /// <summary>How long emotes last and which a player may pick. Plain C#. The numbers are placeholders.</summary>
    public static class EmoteRules
    {
        /// <summary>The ones on the wheel, clockwise from the top. Payday only happens when the money comes in.</summary>
        public static readonly Emote[] Choosable = { Emote.Wave, Emote.Point, Emote.Cheer, Emote.Dance, Emote.Facepalm };

        /// <summary>Seconds to blend in, and out again.</summary>
        public const float FadeSeconds = 0.25f;
        /// <summary>Seconds after one a player picked before they can start another.</summary>
        public const float Cooldown = 0.75f;
        /// <summary>A payday waits this long for someone who is still moving to stand still.</summary>
        public const float PaydayWait = 4f;

        public static bool CanChoose(Emote emote) => Array.IndexOf(Choosable, emote) >= 0;

        /// <summary>It needs no legs, so a passenger can do it too.</summary>
        public static bool CanSit(Emote emote) => emote == Emote.Wave || emote == Emote.Point || emote == Emote.Cheer || emote == Emote.Facepalm;

        public static bool Allows(Emote emote, EmoteBlock block) => (CanSit(emote) ? block & ~EmoteBlock.Seated : block) == EmoteBlock.None;

        /// <summary>It goes on until something stops it.</summary>
        public static bool Loops(Emote emote) => emote == Emote.Dance;

        public static float Seconds(Emote emote)
        {
            switch (emote)
            {
                case Emote.Wave: return 2.4f;
                case Emote.Point: return 2f;
                case Emote.Cheer: return 2.4f;
                case Emote.Facepalm: return 2.8f;
                case Emote.Payday: return 4f;
                default: return Loops(emote) ? float.PositiveInfinity : 0f;
            }
        }
    }

    /// <summary>
    /// One player's emote. The host decides what it is and sends <see cref="Packed"/>, which everyone else shows.
    /// The serial number goes up each time one starts, so the same one twice over is seen twice.
    /// </summary>
    public sealed class EmoteState
    {
        public Emote Current { get; private set; }
        public byte Serial { get; private set; }

        float elapsed, cooldown, payday;

        /// <summary>A player picked one. False if it isn't theirs to pick, something is in the way, or it is too soon.</summary>
        public bool Request(Emote emote, EmoteBlock block)
        {
            if (!EmoteRules.CanChoose(emote) || !EmoteRules.Allows(emote, block) || cooldown > 0f) return false;
            Start(emote);
            cooldown = EmoteRules.Cooldown;
            return true;
        }

        /// <summary>The money came in. Starts on the next tick that nothing is in the way, if that is soon.</summary>
        public void Celebrate() => payday = EmoteRules.PaydayWait;

        public void Tick(float dt, EmoteBlock block)
        {
            cooldown = Math.Max(0f, cooldown - dt);
            if (!EmoteRules.Allows(Current, block)) Cancel();
            if (payday > 0f && EmoteRules.Allows(Emote.Payday, block))
            {
                payday = 0f;
                Start(Emote.Payday);
                return;
            }
            payday = Math.Max(0f, payday - dt);
            if (Current == Emote.None) return;
            elapsed += dt;
            if (elapsed >= EmoteRules.Seconds(Current)) Cancel();
        }

        /// <summary>Stops what they are doing. A payday still waiting stays.</summary>
        public void Cancel() => Current = Emote.None;

        /// <summary>Knocked about: whatever they were doing or about to do is off.</summary>
        public void Stop()
        {
            Cancel();
            payday = 0f;
        }

        void Start(Emote emote)
        {
            Current = emote;
            Serial++;
            elapsed = 0f;
        }

        public ushort Packed => (ushort)((byte)Current | Serial << 8);

        /// <summary>Network clients: take on what the host says.</summary>
        public void Show(ushort packed)
        {
            Current = (Emote)(packed & 0xff);
            Serial = (byte)(packed >> 8);
        }
    }

    /// <summary>
    /// Picking an emote: hold the button, point the mouse or right stick at one, and let go. Without pointing it is
    /// the same one as last time.
    /// </summary>
    public sealed class EmoteWheel
    {
        const float Reach = 120f, DeadZone = 30f; // mouse pixels

        static EmoteWheel latest; // for Dismiss

        public bool IsOpen { get; private set; }

        /// <summary>Closes the wheel opened last, without picking. False if it wasn't open.</summary>
        public static bool Dismiss()
        {
            bool was = latest != null && latest.IsOpen;
            latest?.Close();
            latest = null;
            return was;
        }
        Emote last = EmoteRules.Choosable[0];
        float x, y;

        public void Open()
        {
            IsOpen = true;
            latest = this;
            x = y = 0f;
        }

        public void Close() => IsOpen = false;

        /// <summary>Mouse movement in pixels, and the stick from -1 to 1. Up is positive for both.</summary>
        public void Point(float mouseX, float mouseY, float stickX, float stickY)
        {
            x += mouseX;
            y += mouseY;
            // Pushing the stick says where outright, and letting it spring back keeps that.
            if (stickX * stickX + stickY * stickY > 0.25f) { x = stickX * Reach; y = stickY * Reach; }
            float length = (float)Math.Sqrt(x * x + y * y);
            if (length > Reach) { x *= Reach / length; y *= Reach / length; }
        }

        /// <summary>What letting go would do.</summary>
        public Emote Choice
        {
            get
            {
                if (x * x + y * y < DeadZone * DeadZone) return last;
                int count = EmoteRules.Choosable.Length;
                double turn = Math.Atan2(x, y) / (2 * Math.PI); // clockwise from the top
                return EmoteRules.Choosable[((int)Math.Round(turn * count) + count) % count];
            }
        }

        /// <summary>Closes, having picked this one.</summary>
        public Emote Pick(Emote emote)
        {
            IsOpen = false;
            return last = emote;
        }
    }
}
