#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Downhill.Controls
{
    /// <summary>
    /// Owns this machine's <see cref="DriverProfile"/>, saves and loads its rebinds, and runs
    /// interactive rebinding. There is one player per machine, so there is one set of controls:
    /// WASD or the arrows, and any gamepad.
    ///
    /// Overrides are saved to <see cref="FilePath"/>, on Linux
    /// ~/.config/unity3d/&lt;company&gt;/&lt;product&gt;/Controls.json. A save is refused while a
    /// required binding is missing, so the file on disk is always drivable.
    /// </summary>
    public static class ControlBindings
    {
        public const string FileName = "Controls.json";
        /// <summary>A rebind gives up after this long, as someone with only a gamepad has no Escape to press.</summary>
        public const float RebindSeconds = 10f;

        static DriverProfile driver;
        /// <summary>The overrides as last loaded or saved, so unsaved changes can be reverted.</summary>
        static string savedJson = "";
        static InputActionRebindingExtensions.RebindingOperation operation;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>The last thing a rebind, reset, save or load did, for the Controls screen.</summary>
        public static string Status { get; private set; } = "";

        public static bool IsRebinding => operation != null;

        // Static state survives play sessions when domain reload is off in the editor; start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            CancelRebind();
            if (driver != null && driver.asset != null) driver.asset.Disable(); // stop the old session's actions listening
            driver = null;
            savedJson = "";
            Status = "";
        }

        public static DriverProfile Driver
        {
            get
            {
                EnsureCreated();
                return driver;
            }
        }

        static void EnsureCreated()
        {
            if (driver != null) return;
            SteerCurveProcessor.Register();
            driver = new DriverProfile("Driver", KeyboardDefaults.Wasd, KeyboardDefaults.Arrows);
            Load();
        }

        // ---------- Validation ----------

        /// <summary>Everything required that isn't bound, as messages like "Keyboard: Flip is not bound".</summary>
        public static List<string> Problems()
        {
            var list = new List<string>();
            foreach (var m in Driver.FindMissing()) list.Add(m.Describe());
            return list;
        }

        public static bool HasUnsavedChanges => Driver.asset.SaveBindingOverridesAsJson() != savedJson;

        // ---------- Save, load, revert ----------

        /// <summary>Write the overrides, unless something required is unbound. Keeps the old file on failure.</summary>
        public static bool Save()
        {
            CancelRebind();
            var problems = Problems();
            if (problems.Count > 0)
            {
                Status = "Not saved: " + string.Join("; ", problems);
                return false;
            }

            string json = Driver.asset.SaveBindingOverridesAsJson();
            var data = new Dictionary<string, string> { { Driver.id, json }, { ControlLayout.LayoutKey, ControlLayout.Current.ToString() } };
            string path = FilePath;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // Write next to the real file and swap it in, so a crash mid-write can't leave half a file.
                string temp = path + ".tmp";
                File.WriteAllText(temp, ControlsFile.Write(data));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (Exception e)
            {
                Status = "Couldn't save controls: " + e.Message;
                Debug.LogWarning($"[Controls] Couldn't save {path}: {e.Message}");
                return false;
            }

            savedJson = json;
            Status = "Saved to " + path;
            return true;
        }

        /// <summary>Throw away unsaved changes: the controls go back to what was last loaded or saved.</summary>
        public static void RevertUnsaved()
        {
            CancelRebind();
            ApplyJson(Driver, savedJson);
            Status = "Reverted to the saved controls";
        }

        /// <summary>
        /// Read the saved file. A missing file means defaults; a corrupt, foreign or newer-version
        /// file is ignored with a warning (and left on disk until the next save replaces it); if
        /// the overrides fail to load, or leave a required action unbound, defaults are used for
        /// just what's broken.
        /// </summary>
        static void Load()
        {
            savedJson = "";
            string path = FilePath;
            if (!File.Exists(path)) return;

            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception e)
            {
                Debug.LogWarning($"[Controls] Couldn't read {path}, using default controls: {e.Message}");
                return;
            }

            var result = ControlsFile.Read(text, out var data, out string problem);
            if (result != ControlsFile.Result.Ok)
            {
                Debug.LogWarning($"[Controls] Ignoring {path} ({problem}). Using default controls; saving in the Controls screen (F11) replaces it.");
                return;
            }

            string json = ControlLayout.SavedProfile(data);
            if (json == null) return;
            ApplyJson(driver, json);
            driver.Upgrade(ControlLayout.LayoutOf(data));
            RepairMissing(driver, path);
            savedJson = driver.asset.SaveBindingOverridesAsJson();
        }

        static void ApplyJson(DriverProfile p, string json)
        {
            try
            {
                p.asset.LoadBindingOverridesFromJson(json ?? "");
            }
            catch (Exception e)
            {
                p.asset.RemoveAllBindingOverrides();
                Debug.LogWarning($"[Controls] The saved controls couldn't be loaded, using defaults: {e.Message}");
            }
        }

        /// <summary>A required action left unbound by the file (hand-edited, or older) gets its defaults back, for that action and device only.</summary>
        static void RepairMissing(DriverProfile p, string path)
        {
            foreach (var m in p.FindMissing())
            {
                p.ResetAction(p.Action(m.action), m.family);
                Debug.LogWarning($"[Controls] {path}: {m.Describe()}. Using the default for it.");
            }
        }

        // ---------- Resets ----------

        public static void ResetAction(DriverProfile p, InputAction action)
        {
            CancelRebind();
            p.ResetAction(action, DeviceFamily.Keyboard);
            p.ResetAction(action, DeviceFamily.Gamepad);
            Status = $"{action.name} reset to default";
            var paths = p.BindingPaths();
            foreach (var mine in paths)
            {
                if (mine.action != action.name) continue;
                foreach (var other in paths)
                    if (other.action != mine.action && other.family == mine.family && ControlLayout.Shares(other.action, mine.action) && BindingRules.Overlaps(other.path, mine.path))
                        Status += $". {other.action} uses {Readable(mine.path)} too";
            }
        }

        public static void ResetAll()
        {
            CancelRebind();
            Driver.asset.RemoveAllBindingOverrides();
            Status = "All controls reset to defaults";
        }

        /// <summary>Unbind one binding (for an optional action, or to free a key). Saving is blocked if it leaves a required action unbound.</summary>
        public static void Clear(DriverProfile p, InputAction action, int bindingIndex)
        {
            CancelRebind();
            action.ApplyBindingOverride(bindingIndex, "");
            Status = $"{BindingName(action, bindingIndex)} cleared";
        }

        // ---------- Interactive rebinding ----------

        /// <summary>
        /// Listen for the next key or mouse button (keyboard bindings) or gamepad control (gamepad bindings) and
        /// bind it. Escape cancels, and so does waiting. Moving the mouse or its wheel, the F-keys (debug and menu keys)
        /// and Escape itself can't be bound. If the new control is already used by another binding that is listened to
        /// at the same time, the two swap.
        /// </summary>
        public static void StartRebind(DriverProfile p, InputAction action, int bindingIndex)
        {
            CancelRebind();
            var binding = action.bindings[bindingIndex];
            if (binding.isComposite) return; // rebind the parts, not the composite
            var family = DriverProfile.FamilyOf(binding);
            string oldPath = binding.effectivePath;

            p.rebinding = true;
            p.asset.Disable(); // the Input System refuses to rebind an enabled action

            var op = action.PerformInteractiveRebinding(bindingIndex)
                .WithCancelingThrough("<Keyboard>/escape")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithControlsExcluding("<Keyboard>/escape")
                .WithControlsExcluding("<Gamepad>/start") // the pause menu's
                .OnMatchWaitForAnother(0.1f)
                .WithTimeout(RebindSeconds);
            for (int f = 1; f <= 12; f++) op.WithControlsExcluding($"<Keyboard>/f{f}");
            // Any one of these will do. Of the mouse only its buttons, so that nothing that only moves is taken.
            if (family == DeviceFamily.Gamepad) op.WithControlsHavingToMatchPath("<Gamepad>");
            else
            {
                op.WithControlsHavingToMatchPath("<Keyboard>");
                foreach (string button in MouseButtons) op.WithControlsHavingToMatchPath("<Mouse>/" + button);
            }

            op.OnComplete(o =>
            {
                string newPath = action.bindings[bindingIndex].effectivePath;
                Status = $"{BindingName(action, bindingIndex)} is now {action.GetBindingDisplayString(bindingIndex)}";
                ResolveConflicts(p, action, bindingIndex, oldPath, newPath);
                FinishRebind();
            });
            op.OnCancel(o =>
            {
                Status = "Rebind cancelled";
                FinishRebind();
            });
            operation = op;
            op.Start();
        }

        static readonly string[] MouseButtons = { "leftButton", "rightButton", "middleButton", "forwardButton", "backButton" };

        public static void CancelRebind()
        {
            // Cancel calls OnCancel, which calls FinishRebind.
            if (operation != null) operation.Cancel();
        }

        static void FinishRebind()
        {
            var op = operation;
            operation = null;
            op?.Dispose();
            if (driver != null) driver.rebinding = false; // the next read enables the actions again
        }

        /// <summary>Actions newer than the first controls that nothing on this device presses, for the Controls screen.</summary>
        public static bool IsUnboundNewcomer(string action, DeviceFamily family)
        {
            if (Array.IndexOf(ControlLayout.AddedLater, action) < 0) return false;
            bool any = false;
            foreach (var b in Driver.BindingPaths())
            {
                if (b.action != action || b.family != family) continue;
                if (!BindingRules.IsUnbound(b.path)) return false;
                any = true;
            }
            return any;
        }

        static void ResolveConflicts(DriverProfile p, InputAction action, int bindingIndex, string oldPath, string newPath)
        {
            foreach (var (other, i, path) in p.Swap(action, bindingIndex, oldPath, newPath))
                Status += $". Swapped: {BindingName(other, i)} is now {Readable(path)}";
        }

        static string Readable(string path) =>
            BindingRules.IsUnbound(path) ? "unbound" : InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);

        /// <summary>"Steer left", "Flip", ...: the action plus the composite part, if any.</summary>
        public static string BindingName(InputAction action, int bindingIndex)
        {
            var b = action.bindings[bindingIndex];
            return b.isPartOfComposite ? $"{action.name} {DriverProfile.PartLabel(b.name)}" : action.name;
        }
    }
}
#endif
