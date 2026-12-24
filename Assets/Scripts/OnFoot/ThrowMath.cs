using System;

namespace Downhill.OnFoot
{
    /// <summary>What a player on foot asks to do with the item in their arms, apart from the Use button.</summary>
    public enum HandsDo : byte { None, WindUp, LetGo, Cancel, Turn }

    /// <summary>One such request. The host checks it: see WalkerHands.Ask.</summary>
    public struct HandsAsk
    {
        public HandsDo what;
        /// <summary>LetGo: how long the button was held, in hundredths of a second. The host doesn't take their word for more than it saw.</summary>
        public byte held;
        /// <summary>LetGo: how far above level they look, degrees. The way they face says the rest.</summary>
        public sbyte aim;
    }

    /// <summary>The sums behind throwing, dropping and turning what someone carries. Plain C#, so they are tested. The numbers are placeholders.</summary>
    public static class ThrowMath
    {
        /// <summary>Seconds of holding the button for a full throw, and the longest press that only drops the item.</summary>
        public const float FullCharge = 0.8f, Tap = 0.15f;
        /// <summary>The player's own count may be this much longer than the host's, seconds, as the press can be late to arrive.</summary>
        public const float Slack = 0.15f;
        /// <summary>Of a full throw, for one let go of just after a tap.</summary>
        const float Least = 0.3f;
        /// <summary>Degrees above level for someone who looks straight ahead, and the lowest and highest anyone can throw.</summary>
        const float Lob = 20f, Lowest = -30f, Highest = 65f;
        /// <summary>For this long after letting go, seconds, nothing may be in the way that belongs to whoever threw it.</summary>
        public const float FirstMoment = 0.15f;
        /// <summary>For this long, seconds, running into what they threw doesn't knock the thrower about.</summary>
        public const float OwnThrow = 1f;

        /// <summary>How fast a full throw is, m/s: 4.5 for china, 3.5 for a crate and 0.8 for a piano.</summary>
        public static float TopSpeed(float kg) => 9f / (1f + Math.Max(0f, kg) / 25f);

        /// <summary>How fast it leaves their hands after charging for this many seconds. 0 for a tap.</summary>
        public static float Speed(float kg, float seconds) => IsTap(seconds) ? 0f : TopSpeed(kg) * (Least + (1f - Least) * Share(seconds));

        /// <summary>Written so that nonsense counts as one.</summary>
        public static bool IsTap(float seconds) => !(seconds >= Tap);

        /// <summary>How full the bar is, 0 to 1.</summary>
        public static float Share(float seconds) => IsTap(seconds) ? 0f : Math.Min(1f, (seconds - Tap) / (FullCharge - Tap));

        /// <summary>How long they charged for, going by what they say and never much longer than the host saw.</summary>
        public static float Charge(byte saidHundredths, float seen) => Math.Max(0f, Math.Min(FullCharge, Math.Min(saidHundredths / 100f, seen + Slack)));

        public static byte PackCharge(float seconds) => (byte)Math.Round(Math.Max(0f, Math.Min(FullCharge, seconds)) * 100f);
        public static sbyte PackAim(float degrees) => (sbyte)Math.Round(Math.Max(-90f, Math.Min(90f, degrees)));

        /// <summary>Degrees above level that it leaves at.</summary>
        public static float Elevation(sbyte aim) => Math.Max(Lowest, Math.Min(Highest, Lob + aim));

        /// <summary>
        /// The most a thrown item changes the speed of what it hits, m/s, if it doesn't bounce. PlayerWalker and Animal
        /// go by the same thing from the physics, so this says whom a throw knocks over.
        /// </summary>
        public static float Shove(float kg, float speed, float targetKg) => speed * kg / (kg + targetKg);

        /// <summary>An item turned this many quarters is as wide as it was deep.</summary>
        public static bool Sideways(int quarters) => (quarters & 1) != 0;
    }

    /// <summary>
    /// The throw button held down. The host has one to decide with, and the player's own machine one to show. It is off as
    /// soon as they can't throw, or hold something else, and only a new press starts another.
    /// </summary>
    public sealed class ThrowCharge
    {
        object load;

        public bool Active => load != null;
        public float Seconds { get; private set; }
        /// <summary>Held for longer than a tap, so they can be seen to mean it.</summary>
        public bool Winding => Active && !ThrowMath.IsTap(Seconds);

        /// <param name="held">What is in their arms.</param>
        public void Begin(object held)
        {
            load = held;
            Seconds = 0f;
        }

        public void Cancel() => load = null;

        /// <param name="held">What is in their arms now, or null.</param>
        /// <param name="can">Nothing stops them from throwing.</param>
        public void Tick(float dt, object held, bool can)
        {
            if (!Active) return;
            if (!can || !ReferenceEquals(held, load)) Cancel();
            else Seconds += dt;
        }
    }
}
