// Tests for the Unity-free parts of the rebindable controls, run outside Unity by Tools/run-tests.sh:
// the driving maths (Controls/DriveMath.cs), the required-binding rules (Controls/BindingRules.cs)
// and the save-file envelope (Controls/ControlsFile.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Controls;

static class ControlsTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b) => Math.Abs(a - b) < 1e-5f;

    public static int Run()
    {
        DriveMathTests();
        BindingRuleTests();
        FileTests();
        return failures;
    }

    static void DriveMathTests()
    {
        Console.WriteLine("Drive maths");
        Check(Near(DriveMath.ShapeSteer(0.5f, 1.6f), (float)Math.Pow(0.5, 1.6)), "steer curve: 0.5 -> 0.5^1.6");
        Check(Near(DriveMath.ShapeSteer(-0.5f, 1.6f), -(float)Math.Pow(0.5, 1.6)), "steer curve keeps the sign");
        Check(Near(DriveMath.ShapeSteer(1f, 1.6f), 1f) && Near(DriveMath.ShapeSteer(-1f, 1.6f), -1f), "steer curve reaches full lock");
        Check(DriveMath.ShapeSteer(0f, 1.6f) == 0f, "steer curve: centre stays centre");
        Check(Near(DriveMath.ShapeSteer(0.3f, 1f), 0.3f), "curve 1 is linear");
        Check(Near(DriveMath.ShapeSteer(2f, 1.6f), 1f), "out-of-range stick is clamped");
        Check(DriveMath.ShapeSteer(float.NaN, 1.6f) == 0f, "NaN steer reads as centre");
        Check(Near(DriveMath.ShapeSteer(0.5f, 0f), 0.5f), "a zero curve falls back to linear");
        Check(Near(DriveMath.Throttle(1f, 0f), 1f) && Near(DriveMath.Throttle(0f, 1f), -1f), "throttle: accelerate +1, brake -1");
        Check(Near(DriveMath.Throttle(1f, 1f), 0f), "throttle: both pedals cancel");
        Check(Near(DriveMath.Throttle(0.6f, 0.2f), 0.4f), "throttle: partial triggers subtract");
        Check(Near(DriveMath.Strongest(0.2f, -0.9f), -0.9f) && Near(DriveMath.Strongest(1f, 0.5f), 1f), "strongest of two axes wins");
    }

    static readonly ActionRule[] Rules =
    {
        new ActionRule("Throttle", true), new ActionRule("Brake", true), new ActionRule("Steer", true),
        new ActionRule("Handbrake", false), new ActionRule("Tow", false), new ActionRule("Flip", true),
    };

    static readonly DeviceFamily[] Both = { DeviceFamily.Keyboard, DeviceFamily.Gamepad };

    /// <summary>The Player 1 defaults, as DriverProfile builds them.</summary>
    static List<BindingPath> Defaults() => new List<BindingPath>
    {
        BindingPath.Plain("Throttle", DeviceFamily.Keyboard, "<Keyboard>/w"),
        BindingPath.Plain("Brake", DeviceFamily.Keyboard, "<Keyboard>/s"),
        BindingPath.Part("Steer", DeviceFamily.Keyboard, 2, "left", "<Keyboard>/a"),
        BindingPath.Part("Steer", DeviceFamily.Keyboard, 2, "right", "<Keyboard>/d"),
        BindingPath.Plain("Handbrake", DeviceFamily.Keyboard, "<Keyboard>/space"),
        BindingPath.Plain("Tow", DeviceFamily.Keyboard, "<Keyboard>/e"),
        BindingPath.Plain("Flip", DeviceFamily.Keyboard, "<Keyboard>/r"),
        BindingPath.Plain("Throttle", DeviceFamily.Gamepad, "<Gamepad>/rightTrigger"),
        BindingPath.Plain("Brake", DeviceFamily.Gamepad, "<Gamepad>/leftTrigger"),
        BindingPath.Plain("Steer", DeviceFamily.Gamepad, "<Gamepad>/leftStick/x"),
        BindingPath.Plain("Steer", DeviceFamily.Gamepad, "<Gamepad>/dpad/x"),
        BindingPath.Plain("Handbrake", DeviceFamily.Gamepad, "<Gamepad>/buttonSouth"),
        BindingPath.Plain("Tow", DeviceFamily.Gamepad, "<Gamepad>/buttonWest"),
        BindingPath.Plain("Flip", DeviceFamily.Gamepad, "<Gamepad>/buttonNorth"),
    };

    static List<BindingPath> With(Func<BindingPath, bool> match, string path) =>
        Defaults().Select(b => { if (match(b)) b.path = path; return b; }).ToList();

    static List<MissingBinding> Missing(List<BindingPath> bindings, List<string> unknown = null) =>
        BindingRules.FindMissing(Rules, bindings, Both, unknown);

    static void BindingRuleTests()
    {
        Console.WriteLine("Required bindings");
        Check(Missing(Defaults()).Count == 0, "all bound: nothing missing");

        var noFlip = Missing(With(b => b.action == "Flip" && b.family == DeviceFamily.Keyboard, ""));
        Check(noFlip.Count == 1 && noFlip[0].action == "Flip" && noFlip[0].family == DeviceFamily.Keyboard, "one missing: keyboard Flip cleared");
        Check(noFlip.Count == 1 && noFlip[0].Describe() == "Keyboard: Flip is not bound", "message names device and action");

        var noLeft = Missing(With(b => b.action == "Steer" && b.part == "left", ""));
        Check(noLeft.Count == 1 && noLeft[0].action == "Steer" && noLeft[0].detail == "Steer left is not bound",
            "composite part missing: steer left empty makes keyboard Steer unbound");

        var none = Missing(With(b => b.action == "Throttle" && b.family == DeviceFamily.Gamepad, "<none>"));
        Check(none.Count == 1 && none[0].action == "Throttle" && none[0].family == DeviceFamily.Gamepad, "<none> counts as unbound");
        Check(BindingRules.IsUnbound(null) && BindingRules.IsUnbound("  ") && BindingRules.IsUnbound(" <None> ") && !BindingRules.IsUnbound("<Keyboard>/w"),
            "IsUnbound: null, blank and <none>, but not a real key");
        Check(BindingRules.IsBlankName(" ") && BindingRules.IsBlankName("\t") && BindingRules.IsBlankName("\u001b") && !BindingRules.IsBlankName("") && !BindingRules.IsBlankName("Page Up"),
            "IsBlankName: the characters Linux gives for Space, Tab and Escape, but not a real name or none at all");

        Check(Missing(With(b => b.action == "Tow" || b.action == "Handbrake", "")).Count == 0, "optional actions may be unbound");

        // The stick is cleared but the D-pad still steers: still bound.
        Check(Missing(With(b => b.path == "<Gamepad>/leftStick/x", "")).Count == 0, "a second binding still counts (D-pad without stick)");

        // The keyboard has WASD and arrows: one broken composite is fine while the other is complete.
        var online = Defaults();
        online.Add(BindingPath.Part("Steer", DeviceFamily.Keyboard, 9, "left", ""));
        online.Add(BindingPath.Part("Steer", DeviceFamily.Keyboard, 9, "right", "<Keyboard>/rightArrow"));
        Check(Missing(online).Count == 0, "one complete composite is enough when another is broken");

        var unknown = new List<string>();
        var extra = Defaults();
        extra.Add(BindingPath.Plain("Horn", DeviceFamily.Keyboard, "<Keyboard>/h"));
        extra.Add(BindingPath.Plain("Horn", DeviceFamily.Keyboard, ""));
        Check(Missing(extra, unknown).Count == 0 && unknown.Count == 1 && unknown[0] == "Horn", "unknown or extra action is ignored and reported");

        var older = Defaults().Where(b => b.action != "Flip").ToList(); // as if an older build had no Flip
        var olderMissing = Missing(older);
        Check(olderMissing.Count == 2 && olderMissing.All(m => m.action == "Flip"), "action absent entirely: missing on both devices");

        Check(BindingRules.StableId("Throttle/kb-wasd") == BindingRules.StableId("Throttle/kb-wasd"), "stable binding IDs repeat");
        Check(BindingRules.StableId("Throttle/kb-wasd") != BindingRules.StableId("Throttle/kb-arrows"), "different bindings get different IDs");
    }

    static void FileTests()
    {
        Console.WriteLine("Controls file");
        string inner = "{\"bindings\":[{\"action\":\"Drive/Flip\",\"id\":\"abc\",\"path\":\"<Keyboard>/f\",\"interactions\":\"\",\"processors\":\"\"}]}";
        var profiles = new Dictionary<string, string> { { "P1", inner }, { "P2", "" }, { "Online", "tab\there \\ \"quoted\" \u0001" } };
        string text = ControlsFile.Write(profiles);
        var r = ControlsFile.Read(text, out var back, out string problem);
        Check(r == ControlsFile.Result.Ok && problem == "", "round trip reads back OK");
        Check(back.Count == 3 && back["P1"] == inner && back["P2"] == "" && back["Online"] == profiles["Online"], "round trip keeps every profile exactly, escapes included");

        Check(ControlsFile.Read("", out _, out _) == ControlsFile.Result.Empty, "empty file");
        Check(ControlsFile.Read(text.Substring(0, text.Length / 2), out var half, out _) == ControlsFile.Result.Corrupt && half.Count == 0, "truncated file is corrupt and yields nothing");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":1,\"profiles\":{}} junk", out _, out _) == ControlsFile.Result.Corrupt, "trailing junk is corrupt");
        Check(ControlsFile.Read("[1,2,3]", out _, out _) == ControlsFile.Result.Corrupt, "a JSON array is not a controls file");
        Check(ControlsFile.Read(inner, out _, out _) == ControlsFile.Result.WrongFormat, "a bare Input System override string is the wrong format");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":2,\"profiles\":{}}", out _, out _) == ControlsFile.Result.TooNew, "newer version is refused");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":0,\"profiles\":{}}", out _, out _) == ControlsFile.Result.TooOld, "older version is refused");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":\"1\",\"profiles\":{}}", out _, out _) == ControlsFile.Result.Corrupt, "version must be a number");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":1}", out _, out _) == ControlsFile.Result.Corrupt, "missing profiles is corrupt");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":1,\"profiles\":{\"P1\":5}}", out var bad, out _) == ControlsFile.Result.Corrupt && bad.Count == 0, "non-string profile is corrupt");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":1,\"profiles\":{\"P1\":\"x\",\"Extra\":\"y\"},\"later\":[true,null,-1.5e3]}", out var extra, out _) == ControlsFile.Result.Ok
              && extra.Count == 2, "unknown fields and profiles are kept for the caller to ignore");
        Check(ControlsFile.Read("{\"format\":\"downhill-controls\",\"version\":1,\"profiles\":{\"P1\":\"\\u0041\\/\"}}", out var esc, out _) == ControlsFile.Result.Ok
              && esc["P1"] == "A/", "\\u and \\/ escapes");
        Check(ControlsFile.Read(new string('[', 5000), out _, out _) == ControlsFile.Result.Corrupt, "deep nesting is refused, not a stack overflow");
    }
}
