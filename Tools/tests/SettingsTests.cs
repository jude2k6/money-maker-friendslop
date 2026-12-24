// Tests for what the player's settings may be (Assets/Scripts/Settings/SettingsRules.cs).
using System;
using Downhill.Settings;

static class SettingsTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b) => Math.Abs(a - b) < 1e-3f;

    public static int Run()
    {
        Console.WriteLine("Settings");
        Check(SettingsRules.Sensitivity(0f) == 0.25f && SettingsRules.Sensitivity(99f) == 3f && SettingsRules.Sensitivity(-1f) == 0.25f && SettingsRules.Sensitivity(float.NaN) == 1f
            && SettingsRules.Sensitivity(float.PositiveInfinity) == 3f, "a sensitivity from a file is kept in range");
        Check(SettingsRules.ThirdPersonFov(0) == 55 && SettingsRules.ThirdPersonFov(200) == 90 && SettingsRules.ThirdPersonFov(SettingsRules.UsualThirdPersonFov) == 65, "so is a field of view");
        Check(SettingsRules.RecentreDelay(1f) == 1.5f && SettingsRules.RecentreDelay(-5f) == 0f && SettingsRules.RecentreDelay(100f) == 6f && SettingsRules.RecentreDelay(float.NaN) == 3f
            && SettingsRules.TextScale(1.3f) == 1.25f && SettingsRules.TextScale(40f) == 1.5f && SettingsRules.TextScale(float.NaN) == 1f, "delays and text sizes become ones there are to pick");
        Check(!SettingsRules.Recentres(0f, 100f) && !SettingsRules.Recentres(1.5f, 1f) && SettingsRules.Recentres(1.5f, 2f), "a view only swings back when asked to, after a while");
        Check(Near(SettingsRules.Step(1f, 1, 0.25f, 0.25f, 3f), 1.25f) && Near(SettingsRules.Step(1.1f, -1, 0.25f, 0.25f, 3f), 0.75f) && Near(SettingsRules.Step(3f, 1, 0.25f, 0.25f, 3f), 3f)
            && Near(SettingsRules.Step(0.8f, 1, 0.1f, 0f, 1f), 0.9f) && Near(SettingsRules.Step(0f, -1, 0.1f, 0f, 1f), 0f), "stepping stays on the grid and in range");
        Check(SettingsRules.Speed(20f, false) == "72 km/h" && SettingsRules.Speed(20f, true) == "45 mph" && SettingsRules.Speed(-10f, false) == "36 km/h", "speeds in either unit");
        Check(Near(SettingsRules.UiScale(1920f, 1080f, 1f), 1f) && Near(SettingsRules.UiScale(1920f, 1080f, 1.5f), 1.5f) && Near(SettingsRules.UiScale(640f, 360f, 1f), 0.6f), "menus grow with the screen and the text size");
        Check(Near(SettingsRules.UiScale(1024f, 768f, 1.5f), 1024f / 1060f) && Near(SettingsRules.UiScale(800f, 1080f, 1.5f), 1f), "but never wider than the screen because of the text size");
        Check(Near(SettingsRules.PromptScale(1080f, 1f), 1f) && Near(SettingsRules.PromptScale(1080f, 1.5f), 1.5f) && Near(SettingsRules.PromptScale(360f, 1f), 0.75f), "so do the prompts, which never get too small to read");
        Check(SettingsRules.UsualRecentreDelay == 3f && SettingsRules.UsualThirdPersonFov == 65, "until someone picks otherwise the camera is as it has always been");
        Check(SettingsRules.Meter(0f) == 0f && SettingsRules.Meter(9f) == 1f && SettingsRules.Meter(0.02f) > 0.15f && SettingsRules.Meter(float.NaN) == 0f, "the microphone's bar shows quiet speech");
        var screen = (1920, 1080);
        var reported = new[] { (800, 600), (1920, 1080), (1920, 1080), (320, 200), (3840, 2160) };
        var full = DisplayRules.Sizes(reported, screen, (1920, 1080), false);
        var window = DisplayRules.Sizes(reported, screen, (1920, 1080), true);
        Check(full[0] == (800, 600) && full[full.Count - 1] == screen && full.FindAll(s => s == screen).Count == 1 && !full.Contains((320, 200)) && !full.Contains((3840, 2160)),
            "resolutions come once each, smallest first, and fit the screen");
        Check(!window.Contains(screen) && window.Contains((1280, 720)), "a window is offered nothing as big as the screen");
        Check(DisplayRules.Sizes(new (int, int)[0], (0, 0), (1280, 720), false).Count == 1, "with nothing known there is still the size in use");
        Check(window[DisplayRules.Nearest(window, screen)] == (1680, 1050) && full[DisplayRules.Nearest(full, (800, 600))] == (800, 600), "going to a window takes the biggest that fits");
        Check(DisplayRules.FrameCap(144) == 144 && DisplayRules.FrameCap(7) == 0 && DisplayRules.FrameCap(-1) == 0 && DisplayRules.FrameCapName(0) == "None", "a frame cap from a file is one there is");
        Check(ScreenChoice.TryRead(new ScreenChoice(true, 1280, 720).Write(), out var read) && read.Equals(new ScreenChoice(true, 1280, 720))
            && !ScreenChoice.TryRead("1,0,0", out _) && !ScreenChoice.TryRead("rubbish", out _) && !ScreenChoice.TryRead(null, out _), "the screen to go back to survives a file");
        var trial = new ScreenTrial();
        Check(!trial.Running && !trial.Expired(100f) && trial.SecondsLeft(0f) == 0, "nothing is on trial until something changes");
        trial.Begin(new ScreenChoice(false, 1920, 1080), 10f);
        Check(trial.SecondsLeft(10f) == 15 && trial.SecondsLeft(24.5f) == 1 && !trial.Expired(24.9f) && trial.Expired(25f), "an unconfirmed screen change is undone after 15 seconds");
        trial.Begin(new ScreenChoice(true, 800, 600), 20f);
        Check(trial.Before.Equals(new ScreenChoice(false, 1920, 1080)) && !trial.Expired(25f), "back to the last one that was kept, however many were tried");
        trial.End();
        Check(!trial.Running && !trial.Expired(100f), "keeping it ends the trial");
        return failures;
    }
}
