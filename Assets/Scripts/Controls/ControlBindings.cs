#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using System.IO;
using Downhill.Cars;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Downhill.Controls
{
    /// <summary>
    /// Owns every player's <see cref="DriverProfile"/>, saves and loads their rebinds, and runs
    /// interactive rebinding. Three profiles: Player 1 and Player 2 for split-screen (each with
    /// their own half of the keyboard and their own gamepad bindings), and Online, the one set a
    /// player uses on their own machine (WASD or the arrows, and any gamepad).
    ///
    /// Overrides are saved to <see cref="FilePath"/>, on Linux
    /// ~/.config/unity3d/&lt;company&gt;/&lt;product&gt;/Controls.json. A save is refused while any
    /// profile is missing a required binding, so the file on disk is always drivable.
    /// </summary>
    public static class ControlBindings
    {
        public const string FileName = "Controls.json";

        static List<DriverProfile> profiles;
        /// <summary>The overrides as last loaded or saved, per profile, so unsaved changes can be reverted.</summary>
        static readonly Dictionary<string, string> savedJson = new Dictionary<string, string>();
        static InputActionRebindingExtensions.RebindingOperation operation;
        static DriverProfile operationProfile;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>The last thing a rebind, reset, save or load did, for the Controls screen.</summary>
        public static string Status { get; private set; } = "";

        public static bool IsRebinding => operation != null;

        // Static state survives play sessions when domain reload is off in the editor; start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            CancelRebind();
            if (profiles != null)
                foreach (var p in profiles)
                    if (p.asset != null) p.asset.Disable(); // stop the old session's actions listening
            profiles = null;
            savedJson.Clear();
            Status = "";
        }

        public static IReadOnlyList<DriverProfile> All
        {
            get
            {
                EnsureCreated();
                return profiles;
            }
        }

        public static DriverProfile Player1 => All[0];
        public static DriverProfile Player2 => All[1];
        public static DriverProfile Online => All[2];

        /// <summary>The profile a keyboard scheme maps to: WASD is Player 1, Arrows is Player 2, Both is the online set.</summary>
        public static DriverProfile For(LocalCarInput.Scheme scheme) =>
            scheme == LocalCarInput.Scheme.WASD ? Player1 : scheme == LocalCarInput.Scheme.Arrows ? Player2 : Online;

        static void EnsureCreated()
        {
            if (profiles != null) return;
            SteerCurveProcessor.Register();
            profiles = new List<DriverProfile>
            {
                new DriverProfile("P1", "Player 1", KeyboardDefaults.Wasd),
                new DriverProfile("P2", "Player 2", KeyboardDefaults.Arrows),
                new DriverProfile("Online", "Online", KeyboardDefaults.Wasd, KeyboardDefaults.Arrows),
            };
            Load();
        }

        // ---------- Validation ----------

        /// <summary>Everything required that isn't bound, across all profiles, as messages like "Player 1 keyboard: Flip is not bound".</summary>
        public static List<string> Problems()
        {
            var list = new List<string>();
            foreach (var p in All)
                foreach (var m in p.FindMissing())
                    list.Add(m.Describe(p.label));
            return list;
        }

        public static bool HasUnsavedChanges
        {
            get
            {
                foreach (var p in All)
                {
                    savedJson.TryGetValue(p.id, out string saved);
                    if ((saved ?? "") != p.asset.SaveBindingOverridesAsJson()) return true;
                }
                return false;
            }
        }

        // ---------- Save, load, revert ----------

        /// <summary>Write every profile's overrides, unless something required is unbound. Keeps the old file on failure.</summary>
        public static bool Save()
        {
            CancelRebind();
            var problems = Problems();
            if (problems.Count > 0)
            {
                Status = "Not saved: " + string.Join("; ", problems);
                return false;
            }

            var data = new List<KeyValuePair<string, string>>();
            foreach (var p in All) data.Add(new KeyValuePair<string, string>(p.id, p.asset.SaveBindingOverridesAsJson()));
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

            foreach (var kv in data) savedJson[kv.Key] = kv.Value;
            Status = "Saved to " + path;
            return true;
        }

        /// <summary>Throw away unsaved changes: every profile goes back to what was last loaded or saved.</summary>
        public static void RevertUnsaved()
        {
            CancelRebind();
            foreach (var p in All)
            {
                savedJson.TryGetValue(p.id, out string json);
                ApplyJson(p, json);
            }
            Status = "Reverted to the saved controls";
        }

        /// <summary>
        /// Read the saved file. A missing file means defaults; a corrupt, foreign or newer-version
        /// file is ignored with a warning (and left on disk until the next save replaces it); a
        /// profile that fails to load, or leaves a required action unbound, falls back to defaults
        /// for just what's broken.
        /// </summary>
        static void Load()
        {
            savedJson.Clear();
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

            foreach (var p in profiles)
            {
                if (!data.TryGetValue(p.id, out string json)) continue;
                ApplyJson(p, json);
                RepairMissing(p, path);
                savedJson[p.id] = p.asset.SaveBindingOverridesAsJson();
            }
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
                Debug.LogWarning($"[Controls] {p.label}'s saved controls couldn't be loaded, using defaults: {e.Message}");
            }
        }

        /// <summary>A required action left unbound by the file (hand-edited, or older) gets its defaults back, for that action and device only.</summary>
        static void RepairMissing(DriverProfile p, string path)
        {
            foreach (var m in p.FindMissing())
            {
                p.ResetAction(p.Action(m.action), m.family);
                Debug.LogWarning($"[Controls] {path}: {m.Describe(p.label)}. Using the default for it.");
            }
        }

        // ---------- Resets ----------

        public static void ResetAction(DriverProfile p, InputAction action)
        {
            CancelRebind();
            p.ResetAction(action, DeviceFamily.Keyboard);
            p.ResetAction(action, DeviceFamily.Gamepad);
            Status = $"{p.label}: {action.name} reset to default";
        }

        public static void ResetProfile(DriverProfile p)
        {
            CancelRebind();
            p.asset.RemoveAllBindingOverrides();
            Status = $"{p.label}: all controls reset to defaults";
        }

        /// <summary>Unbind one binding (for an optional action, or to free a key). Saving is blocked if it leaves a required action unbound.</summary>
        public static void Clear(DriverProfile p, InputAction action, int bindingIndex)
        {
            CancelRebind();
            action.ApplyBindingOverride(bindingIndex, "");
            Status = $"{p.label}: {BindingName(action, bindingIndex)} cleared";
        }

        // ---------- Interactive rebinding ----------

        /// <summary>
        /// Listen for the next key (keyboard bindings) or gamepad control (gamepad bindings) and
        /// bind it. Escape cancels. The mouse, the F-keys (debug and menu keys) and Escape itself
        /// can't be bound. If the new control is already used by another binding of this player in
        /// the same family, the two swap; if it's used by the other split-screen player's keyboard,
        /// the binding goes through with a warning.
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
            operationProfile = p;

            var op = action.PerformInteractiveRebinding(bindingIndex)
                .WithCancelingThrough("<Keyboard>/escape")
                .WithControlsExcluding("<Mouse>")
                .WithControlsExcluding("<Pointer>")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithControlsExcluding("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f);
            for (int f = 1; f <= 12; f++) op.WithControlsExcluding($"<Keyboard>/f{f}");
            op.WithControlsHavingToMatchPath(family == DeviceFamily.Keyboard ? "<Keyboard>" : "<Gamepad>");

            op.OnComplete(o =>
            {
                string newPath = action.bindings[bindingIndex].effectivePath;
                Status = $"{p.label}: {BindingName(action, bindingIndex)} is now {action.GetBindingDisplayString(bindingIndex)}";
                ResolveConflicts(p, action, bindingIndex, family, oldPath, newPath);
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

        public static void CancelRebind()
        {
            // Cancel calls OnCancel, which calls FinishRebind.
            if (operation != null) operation.Cancel();
        }

        static void FinishRebind()
        {
            var op = operation;
            operation = null;
            var p = operationProfile;
            operationProfile = null;
            op?.Dispose();
            if (p != null)
            {
                p.rebinding = false;
                // Re-enabled on the next read by a car; enabling here would also enable unused profiles.
                if (p.used) p.asset.Enable();
            }
        }

        static void ResolveConflicts(DriverProfile p, InputAction action, int bindingIndex, DeviceFamily family, string oldPath, string newPath)
        {
            if (BindingRules.IsUnbound(newPath) || SamePath(oldPath, newPath)) return;

            // Same player, same device family: swap, so no two of their actions share a control.
            foreach (var other in p.map.actions)
            {
                var bindings = other.bindings;
                for (int i = 0; i < bindings.Count; i++)
                {
                    if (other == action && i == bindingIndex) continue;
                    var b = bindings[i];
                    if (b.isComposite || DriverProfile.FamilyOf(b) != family || !SamePath(b.effectivePath, newPath)) continue;
                    other.ApplyBindingOverride(i, oldPath ?? "");
                    Status += $". Swapped: {BindingName(other, i)} is now {Readable(oldPath)}";
                }
            }

            // Split-screen players share one keyboard: warn rather than silently steal the other's key.
            if (family != DeviceFamily.Keyboard || (p != Player1 && p != Player2)) return;
            var otherPlayer = p == Player1 ? Player2 : Player1;
            foreach (var other in otherPlayer.map.actions)
            {
                var bindings = other.bindings;
                for (int i = 0; i < bindings.Count; i++)
                {
                    var b = bindings[i];
                    if (b.isComposite || DriverProfile.FamilyOf(b) != DeviceFamily.Keyboard || !SamePath(b.effectivePath, newPath)) continue;
                    Status += $". Warning: {otherPlayer.label} also uses {Readable(newPath)} for {BindingName(other, i)}";
                }
            }
        }

        static bool SamePath(string a, string b) =>
            !BindingRules.IsUnbound(a) && !BindingRules.IsUnbound(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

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
