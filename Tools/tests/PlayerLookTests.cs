// Tests for packed player looks (Assets/Scripts/Animation/PlayerLook.cs).
using System;
using System.Linq;
using Downhill.Animation;

static class PlayerLookTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Console.WriteLine("Player looks");
        var slots = (LookSlot[])Enum.GetValues(typeof(LookSlot));
        Check(slots.Length == PlayerLook.SlotCount && PlayerLook.SlotCount <= 8 && slots.All(s => PlayerLook.Choices(s) <= 256), "every slot and choice fits in the packed number");
        Check(PlayerLook.HatParts.Length == PlayerLook.HatNames.Length, "every hat has a name");
        Check(slots.All(s => new PlayerLook()[s] == 0), "a new player is as the model was made");
        var look = new PlayerLook();
        foreach (var s in slots) look[s] = PlayerLook.Choices(s) - 1;
        Check(slots.All(s => look[s] == PlayerLook.Choices(s) - 1), "slots keep their own choices");
        look[LookSlot.Hat] = 1;
        Check(look[LookSlot.Skin] == PlayerLook.SkinTones.Length && look[LookSlot.HatColor] == PlayerLook.Choices(LookSlot.HatColor) - 1, "changing one leaves its neighbours alone");
        Check(new PlayerLook(look.packed).Equals(look) && look.Checked().Equals(look), "it survives being saved as a number");
        var bad = new PlayerLook(ulong.MaxValue).Checked();
        Check(bad.packed == 0, "choices that don't exist go back to the default");
        var mixed = new PlayerLook(0xFF_00_00_03_00_FF_02UL).Checked();
        Check(mixed[LookSlot.Skin] == 2 && mixed[LookSlot.Hat] == 0 && mixed[LookSlot.Overalls] == 3 && mixed.packed >> 56 == 0, "only the bad parts of a look are dropped");
        var random = new Random(5);
        bool allReal = true;
        for (int i = 0; i < 200; i++)
        {
            var any = PlayerLook.Random(random);
            allReal &= any.Checked().Equals(any);
        }
        Check(allReal, "random looks use only real choices");
        return failures;
    }
}
