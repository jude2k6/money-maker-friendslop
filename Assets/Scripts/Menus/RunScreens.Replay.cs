using Downhill.Controls;
using Downhill.Networking;
using Downhill.Replay;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Menus
{
    // The best crash of the run, beside the awards. Everyone has the same clip, but each player watches or skips it alone.
    public partial class RunScreens
    {
        const float ReplayWait = 12f; // seconds after the run ends in which it still starts by itself
        const float ReplayDeaf = 0.5f;

        NetworkCrashReplay replay; // null with a run prefab from before there was one
        CrashTheatre theatre;
        float replayUntil, skippableFrom;

        void DrawBestCrash()
        {
            if (replay == null || replay.Clip == null) return;
            gui.Heading("Best crash");
            gui.Line(WhoseCrash, CrashFacts.Of(replay.Clip).Describe(replay.Clip.speed, Settings.GameSettings.SpeedInMph));
            gui.Button("watch crash", theatre != null ? "Setting the scene..." : "Watch the crash", StartReplay, Narrow);
        }

        string WhoseCrash => replay.Clip.Star.player < 0 ? "The wreck" : RunText.Player(replay.Clip.Star.player, Me);

        void StartReplay()
        {
            replayUntil = 0f;
            if (theatre != null || replay == null || replay.Clip == null) return;
            var mountain = run.Mountain;
            theatre = CrashTheatre.Show(replay.Clip, NetworkCrashReplay.Config, run.NetworkManager.NetworkConfig.PlayerPrefab,
                mountain != null ? mountain.Catalogue : null, mountain != null ? mountain.Layout : null);
            skippableFrom = 0f;
        }

        void StopReplay()
        {
            if (theatre == null) return;
            theatre.gameObject.SetActive(false); // or the game's own view would show without its weather for a frame
            Destroy(theatre.gameObject);
            theatre = null;
            gate.Shut(); // or the button that skipped it would press one here
        }

        /// <summary>True while it has the screen and the controls.</summary>
        bool WatchReplay()
        {
            bool onPage = open && !Covered && Team != null && Current == Page.Over && replay != null && replay.Clip != null;
            if (!onPage)
            {
                StopReplay();
                return false;
            }
            if (Time.unscaledTime < replayUntil) StartReplay();
            if (theatre == null || !theatre.Playing && !theatre.Done) return false;

            if (skippableFrom == 0f) skippableFrom = Time.unscaledTime + ReplayDeaf;
            var input = MenuControls.Read();
            bool skip = Time.unscaledTime > skippableFrom && (input.submitPressed || input.cancelPressed || DriverControls.MenuPressed);
            if (skip || theatre.Done) StopReplay();
            DriverControls.SetMenuOpen(this, true);
            return true;
        }

        void DrawReplay(float width, float height)
        {
            const float bar = 70f;
            GUI.Box(new Rect(0f, 0f, width, bar), $"Best crash: {WhoseCrash}, {CrashFacts.Of(replay.Clip).Describe(replay.Clip.speed, Settings.GameSettings.SpeedInMph)}", MenuStyle.Cover);
            GUI.Box(new Rect(0f, height - bar, width, bar), DriverControls.OnGamepad ? "A skips" : "Enter or a click skips", MenuStyle.Cover);
            if (Event.current.type == EventType.MouseDown && Time.unscaledTime > skippableFrom) { Event.current.Use(); StopReplay(); }
        }
    }
}
