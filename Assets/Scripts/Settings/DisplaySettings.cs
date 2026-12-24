using System.Collections.Generic;
using UnityEngine;

namespace Downhill.Settings
{
    /// <summary>
    /// The window, resolution, vsync and frame cap. Unity remembers the window and resolution itself; vsync and the
    /// cap are kept in PlayerPrefs, and until picked stay as the project has them. While a new resolution is on trial
    /// the old one is saved too, so that a game that is quit or crashes then starts with the old one.
    /// </summary>
    public static class DisplaySettings
    {
        public const string UndoPref = "DisplayUndo", CapPref = "FrameCap";
        const string VSyncPref = "VSync";

        public static readonly ScreenTrial Trial = new ScreenTrial();
        static bool quitting;

        public static bool VSync
        {
            get => QualitySettings.vSyncCount > 0;
            set
            {
                PlayerPrefs.SetInt(VSyncPref, value ? 1 : 0);
                PlayerPrefs.Save();
                QualitySettings.vSyncCount = value ? 1 : 0;
            }
        }

        /// <summary>Frames per second, or 0 for no cap. Vsync goes first where both are on.</summary>
        public static int FrameCap
        {
            get => DisplayRules.FrameCap(PlayerPrefs.GetInt(CapPref, 0));
            set
            {
                PlayerPrefs.SetInt(CapPref, DisplayRules.FrameCap(value));
                PlayerPrefs.Save();
                ApplyCap();
            }
        }

        public static ScreenChoice Current => new ScreenChoice(Screen.fullScreenMode == FullScreenMode.Windowed, Screen.width, Screen.height);

        public static (int w, int h) Desktop
        {
            get
            {
                var display = Display.main;
                return display.systemWidth > 0 ? (display.systemWidth, display.systemHeight) : (Screen.currentResolution.width, Screen.currentResolution.height);
            }
        }

        public static List<(int w, int h)> Sizes(bool window)
        {
            var reported = new List<(int w, int h)>();
            foreach (var r in Screen.resolutions) reported.Add((r.width, r.height));
            return DisplayRules.Sizes(reported, Desktop, (Screen.width, Screen.height), window);
        }

        /// <summary>Changes the screen, to be undone unless <see cref="Keep"/> follows in time.</summary>
        public static void Try(ScreenChoice choice)
        {
            Trial.Begin(Current, Time.unscaledTime);
            PlayerPrefs.SetString(UndoPref, Trial.Before.Write());
            PlayerPrefs.Save();
            Set(choice);
        }

        public static void Keep()
        {
            Trial.End();
            Forget();
        }

        public static void GoBack()
        {
            // Not on the way out, when it may no longer take: the saved copy does it at the next start.
            if (!Trial.Running || quitting) return;
            Set(Trial.Before);
            Trial.End();
            Forget();
        }

        static void OnQuitting() => quitting = true;

        static void Forget()
        {
            PlayerPrefs.DeleteKey(UndoPref);
            PlayerPrefs.Save();
        }

        static void Set(ScreenChoice c) => Screen.SetResolution(c.width, c.height, c.window ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);

        static void ApplyCap() => Application.targetFrameRate = FrameCap == 0 ? -1 : FrameCap;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            Trial.End();
            quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
            if (PlayerPrefs.HasKey(VSyncPref)) QualitySettings.vSyncCount = PlayerPrefs.GetInt(VSyncPref) == 1 ? 1 : 0;
            if (PlayerPrefs.HasKey(CapPref)) ApplyCap();
            if (!PlayerPrefs.HasKey(UndoPref)) return;
            if (ScreenChoice.TryRead(PlayerPrefs.GetString(UndoPref), out var before)) Set(before);
            Forget();
        }
    }
}
