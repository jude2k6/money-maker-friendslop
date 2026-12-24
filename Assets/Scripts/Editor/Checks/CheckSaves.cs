using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Networking;
using Downhill.Rules.Run;
using Downhill.Settings;
using UnityEditor;
using UnityEngine;

namespace Downhill.EditorTools.Checks
{
    /// <summary>Whether the paint, look, controls, tuning, name, address and settings saved on this machine still load. Only reads them.</summary>
    static class CheckSaves
    {
        // As in CarPaint, which keeps them to itself.
        const string PaintKey = "PaintJob", LookKey = "PlayerLook";

        internal static void Run(CheckReport report)
        {
            if (TryPacked(report, "Saved paint", PaintKey, "paint the car (pause menu, Paint and clothes)", out ulong packed))
            {
                var job = new PaintJob(packed);
                var panels = Enumerable.Range(0, PaintJob.PanelCount).Select(i => (PaintPanel)i).ToList();
                string colors = string.Join(", ", panels.Where(p => job[p] > 0 && job[p] <= PaintJob.Palette.Length).Select(p => $"{p} {PaintJob.Palette[job[p] - 1].name}"));
                if (!job.Checked().Equals(job)) report.Warn("Saved paint", "it has a colour or finish that no longer exists, which goes back to the default", "Repaint the car (pause menu, Paint and clothes). Colours should only ever be added to the end of PaintJob.Palette");
                else if (panels.Any(p => job.Finish(p) != PaintFinish.Factory))
                {
                    report.Pass("Saved paint loads", $"{(colors.Length > 0 ? colors : "default colours")}, with finishes");
                    report.Skip("Paint saved before there were finishes", "yours has finishes, so it is newer. The tests cover old ones");
                }
                else report.Pass("Saved paint loads, and has no finishes, as if saved before there were any", colors.Length > 0 ? colors : "default colours");
            }
            if (TryPacked(report, "Saved clothes", LookKey, "dress the driver (pause menu, Paint and clothes)", out packed))
            {
                var look = new PlayerLook(packed);
                if (look.Checked().Equals(look)) report.Pass("Saved clothes load", PlayerLook.HatNames[look[LookSlot.Hat]]);
                else report.Warn("Saved clothes", "something they had on no longer exists, and goes back to the default", "Pick again (pause menu, Paint and clothes)");
            }
            Controls(report);
            Tuning(report);
            NameAndAddress(report);
            Season(report);
            Career(report);
            Settings(report);
        }

        static bool TryPacked(CheckReport report, string what, string key, string how, out ulong packed)
        {
            packed = 0;
            string saved = PlayerPrefs.GetString(key, "");
            if (saved.Length == 0) { report.Skip(what, "none is saved on this machine", $"To check it, {how} in play first"); return false; }
            if (ulong.TryParse(saved, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out packed)) return true;
            report.Fail(what, $"'{saved}' can't be read, so the defaults are used", $"Save it again: {how}");
            return false;
        }

        static void Controls(CheckReport report)
        {
#if ENABLE_INPUT_SYSTEM
            const string again = "Set the controls again (F11) and save. If the file is fine, a binding's fixed id in DriverProfile was changed";
            string path = ControlBindings.FilePath;
            if (!File.Exists(path)) { report.Skip("Saved controls", "none are saved on this machine", "To check them, change a key (F11) and save it in play first"); return; }
            var result = ControlsFile.Read(File.ReadAllText(path), out var profiles, out string problem);
            if (result != ControlsFile.Result.Ok) { report.Fail("Saved controls", $"{path} is ignored: {problem}", again); return; }

            // A set of controls of our own, so the game's and the file stay as they are.
            SteerCurveProcessor.Register();
            var mine = new DriverProfile("Driver", KeyboardDefaults.Wasd, KeyboardDefaults.Arrows);
            try
            {
                string json = ControlLayout.SavedProfile(profiles);
                if (json == null) { report.Fail("Saved controls", "the file has none for the driver", again); return; }
                if (string.IsNullOrEmpty(json)) { report.Pass("Saved controls load", "all defaults"); return; }
                int saved = JsonUtility.FromJson<Overrides>(json)?.bindings?.Length ?? 0;
                UnityEngine.InputSystem.InputActionRebindingExtensions.LoadBindingOverridesFromJson(mine.asset, json);
                int loaded = JsonUtility.FromJson<Overrides>(UnityEngine.InputSystem.InputActionRebindingExtensions.SaveBindingOverridesAsJson(mine.asset))?.bindings?.Length ?? 0;
                var wrong = mine.FindMissing().Select(m => m.Describe()).ToList();
                if (loaded != saved) wrong.Insert(0, $"{saved - loaded} of the {saved} changed keys and buttons no longer match anything");
                if (wrong.Count > 0) report.Fail("Saved controls", CheckReport.Examples(wrong), again);
                else report.Pass("Saved controls load", saved == 0 ? "all defaults" : $"{saved} changed keys or buttons all found their action");
            }
            finally { UnityEngine.Object.DestroyImmediate(mine.asset); }
#else
            report.Skip("Saved controls", "the Input System is off", "Project Settings > Player > Active Input Handling: Both");
#endif
        }

        /// <summary>Enough of the Input System's own format to count what is in it.</summary>
        [Serializable]
        class Overrides
        {
            [Serializable] public class Binding { public string id = ""; }
            public Binding[] bindings = new Binding[0];
        }

        static void NameAndAddress(CheckReport report)
        {
            const string what = "Saved name and address";
            if (!File.Exists(NetSession.LastPath)) { report.Skip(what, "none are saved on this machine", "To check them, host or join a game from NetTest first"); return; }
            var last = JoinFile.Read(File.ReadAllText(NetSession.LastPath));
            if (last.address.Length > 0 && last.port != 0) report.Pass(what + " load", last.name.Length > 0 ? "with a name" : "without a name, so they are Player 1, 2 and so on");
            else report.Fail(what, "there is no address or port in the file, so the default is used", "Host or join from NetTest again, which writes a new file");
        }

        static void Season(CheckReport report)
        {
            const string what = "Saved season";
            var found = new RunSaveFile(NetworkRun.SavePath, CarFitter.Config).Look();
            if (!found.Any) report.Skip(what, "none is saved on this machine", "To check it, host NetTest and start a Season first");
            else if (found.problem.Length > 0) report.Fail(what, found.problem, "If nobody touched the file, RunCodec changed without raising RunSave.Version");
            else report.Pass(what + " loads", $"before mountain {found.saved.run.state.mountain + 1}"); // no names in a report
        }

        static void Career(CheckReport report)
        {
            const string what = "Career totals";
            if (!File.Exists(CareerKeeper.SavePath)) { report.Skip(what, "none are saved on this machine", "To check them, finish a mountain in NetTest first"); return; }
            var found = new CareerFile(CareerKeeper.SavePath).Load();
            if (found.problem.Length > 0) report.Fail(what, found.problem, "If nobody touched the file, CareerFile's format changed without raising its Version");
            else report.Pass(what + " load", $"{found.book.counted.Count} mountains counted");
        }

        static void Settings(CheckReport report)
        {
            const string again = "Pick it again in Settings. If nobody edited it, a choice was taken out of SettingsRules or ViewMath";
            var wrong = new List<string>();
            int saved = 0;
            void Look(string key, bool whole, float used)
            {
                if (!PlayerPrefs.HasKey(key)) return;
                saved++;
                float kept = whole ? PlayerPrefs.GetInt(key) : PlayerPrefs.GetFloat(key);
                if (!(Mathf.Abs(kept - used) < 1e-3f)) wrong.Add($"{key} is {kept}, so {used} is used");
            }
            foreach (var (key, whole, used) in GameSettings.Numbers) Look(key, whole, used());
            Look(DisplaySettings.CapPref, true, DisplaySettings.FrameCap);
            if (saved == 0) report.Skip("Saved settings", "no camera, text or frame settings are saved on this machine", "To check them, change some in Settings in play first");
            else report.Judge("Saved settings are ones there are to pick", saved, wrong, again, CheckResult.Warn);

            string before = PlayerPrefs.GetString(DisplaySettings.UndoPref, "");
            if (before.Length > 0) report.Note("A screen change was never confirmed", $"the next play goes back to {before} (window, width, height)");
        }

        static void Tuning(CheckReport report)
        {
            var found = new[] { CarTuning.PersistentPath, CarTuning.ProjectPath }.Where(File.Exists).ToList();
            if (found.Count == 0) { report.Skip("Saved tuning", "none is saved", "To check it, press Save in the F10 panel first"); return; }
            var wrong = new List<string>();
            foreach (string path in found)
            {
                try
                {
                    var tuning = CarTuning.FromJson(File.ReadAllText(path));
                    foreach (var field in typeof(CarTuning).GetFields().Where(f => !f.IsStatic && f.FieldType == typeof(float)))
                    {
                        float value = (float)field.GetValue(tuning);
                        if (float.IsNaN(value) || value < 0f) wrong.Add($"{path}: {field.Name} is {value}");
                    }
                }
                catch (ArgumentException e) { wrong.Add($"{path} can't be read: {e.Message}"); }
            }
            report.Judge("Saved tuning loads", found.Count, wrong, "Press Reset and Save in the F10 panel, or delete the file");
        }
    }
}
