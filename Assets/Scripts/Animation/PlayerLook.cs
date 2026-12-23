using System;
using Downhill.Cars;

namespace Downhill.Animation
{
    /// <summary>What can be changed about a player. Saved by number, so only add to the end, up to 8.</summary>
    public enum LookSlot { Skin, Hat, HatColor, Overalls, Trim, Gloves, Boots }

    /// <summary>
    /// How a player looks, packed into one number (a byte per slot) like a PaintJob. 0 is how the model was made,
    /// except for the overalls, where it is the player's own colour. Colours of clothes are places in
    /// PaintJob.Palette, from 1.
    /// </summary>
    public struct PlayerLook : IEquatable<PlayerLook>
    {
        public const int SlotCount = 7;

        /// <summary>Name and 0xRRGGBB, from 1. Saved by position, so only add to the end.</summary>
        public static readonly (string name, int rgb)[] SkinTones =
        {
            ("Porcelain", 0xF2D3BC), ("Fair", 0xE4B48F), ("Tan", 0xCC946B), ("Olive", 0xB08A5B),
            ("Brown", 0x8D5A3B), ("Dark brown", 0x643C28), ("Deep", 0x42281C), ("Travel sick", 0x9DB77A),
        };

        /// <summary>The model has a part called Hat_ and each of these. Saved by position, so only add to the end.</summary>
        public static readonly string[] HatParts = { "Crash", "Hard", "Bobble", "Cap", "Hair" };
        public static readonly string[] HatNames = { "Crash helmet", "Hard hat", "Bobble hat", "Cap", "Bare head" };

        public ulong packed;

        public PlayerLook(ulong packed) => this.packed = packed;

        /// <summary>How many choices a slot has, counting 0.</summary>
        public static int Choices(LookSlot slot) =>
            slot == LookSlot.Skin ? SkinTones.Length + 1 : slot == LookSlot.Hat ? HatParts.Length : PaintJob.Palette.Length + 1;

        public int this[LookSlot slot]
        {
            get => (int)(packed >> 8 * (int)slot & 0xFF);
            set
            {
                if (value < 0 || value >= Choices(slot)) throw new ArgumentOutOfRangeException(nameof(value));
                int shift = 8 * (int)slot;
                packed = packed & ~(0xFFUL << shift) | (ulong)value << shift;
            }
        }

        /// <summary>The same look with anything that doesn't exist put back to the default. For saves and other players' choices.</summary>
        public PlayerLook Checked()
        {
            var ok = new PlayerLook();
            for (int i = 0; i < SlotCount; i++)
            {
                var slot = (LookSlot)i;
                if (this[slot] < Choices(slot)) ok[slot] = this[slot];
            }
            return ok;
        }

        public static PlayerLook Random(Random random)
        {
            var look = new PlayerLook();
            for (int i = 0; i < SlotCount; i++) look[(LookSlot)i] = random.Next(Choices((LookSlot)i));
            return look;
        }

        public bool Equals(PlayerLook other) => packed == other.packed;
        public override bool Equals(object obj) => obj is PlayerLook other && Equals(other);
        public override int GetHashCode() => packed.GetHashCode();
    }
}
