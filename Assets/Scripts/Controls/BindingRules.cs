using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Downhill.Controls
{
    /// <summary>Which kind of device a binding belongs to. Each player has one set of each.</summary>
    public enum DeviceFamily { Keyboard, Gamepad }

    /// <summary>One driving action and whether a player must always have it bound.</summary>
    public readonly struct ActionRule
    {
        public readonly string name;
        public readonly bool required;

        public ActionRule(string name, bool required)
        {
            this.name = name;
            this.required = required;
        }
    }

    /// <summary>
    /// One binding as the validator sees it: which action and device family it drives, the path
    /// it currently uses, and, for a part of a composite (keyboard steer left/right), which
    /// composite it belongs to and the part's readable name.
    /// </summary>
    public struct BindingPath
    {
        public string action;
        public DeviceFamily family;
        /// <summary>-1 for a plain binding. Otherwise any number shared by the parts of one composite.</summary>
        public int composite;
        /// <summary>Readable part name such as "left", used in messages. Empty for plain bindings.</summary>
        public string part;
        /// <summary>The effective path (the override if there is one, else the default).</summary>
        public string path;
        /// <summary>The player chose this path, or cleared it.</summary>
        public bool overridden;
        /// <summary>Which of the action's defaults it is (see <see cref="DefaultBinding.slot"/>).</summary>
        public string slot;

        public static BindingPath Plain(string action, DeviceFamily family, string path) =>
            new BindingPath { action = action, family = family, composite = -1, part = "", path = path };

        public static BindingPath Part(string action, DeviceFamily family, int composite, string part, string path) =>
            new BindingPath { action = action, family = family, composite = composite, part = part, path = path };
    }

    /// <summary>A required action that a device family has no working binding for.</summary>
    public struct MissingBinding
    {
        public string action;
        public DeviceFamily family;
        /// <summary>For example "Flip is not bound" or "Steer left is not bound".</summary>
        public string detail;

        public string Describe() => $"{(family == DeviceFamily.Keyboard ? "Keyboard" : "Gamepad")}: {detail}";
    }

    /// <summary>
    /// Rules for which bindings a player must have before their controls can be saved, kept free
    /// of UnityEngine so they can be tested outside the editor.
    /// </summary>
    public static class BindingRules
    {
        /// <summary>
        /// A path that drives nothing: missing, blank, or the Input System's "&lt;none&gt;"
        /// placeholder. Clearing a binding in the Controls screen sets an empty override path.
        /// </summary>
        public static bool IsUnbound(string path) =>
            string.IsNullOrWhiteSpace(path) || path.Trim().Equals("<none>", StringComparison.OrdinalIgnoreCase);

        /// <summary>A name for a control that is there but shows as nothing, such as a space or a tab.</summary>
        public static bool IsBlankName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (char c in name) if (char.IsControl(c)) return true;
            return string.IsNullOrWhiteSpace(name);
        }

        /// <summary>
        /// Whether two paths are pressed by the same thing: the same control, or one inside the other, as the D-pad's
        /// right is inside its left-and-right axis.
        /// </summary>
        public static bool Overlaps(string a, string b)
        {
            if (IsUnbound(a) || IsUnbound(b)) return false;
            a = a.ToLowerInvariant();
            b = b.ToLowerInvariant();
            return a == b || Covers(a, b) || Covers(b, a);
        }

        static bool Covers(string whole, string part)
        {
            if (part.StartsWith(whole + "/", StringComparison.Ordinal)) return true;
            bool x = whole.EndsWith("/x", StringComparison.Ordinal), y = whole.EndsWith("/y", StringComparison.Ordinal);
            if (!x && !y) return false;
            string of = whole.Substring(0, whole.Length - 2);
            return x ? part == of + "/left" || part == of + "/right" : part == of + "/up" || part == of + "/down";
        }

        /// <summary>
        /// Whether the player has moved some other action onto this binding's control, on the same device. A default
        /// added since they saved would then make one control do two things.
        /// </summary>
        public static bool IsTaken(BindingPath binding, IEnumerable<BindingPath> bindings)
        {
            foreach (var b in bindings)
                if (b.overridden && b.action != binding.action && b.family == binding.family && Overlaps(b.path, binding.path)) return true;
            return false;
        }

        /// <summary>
        /// What else has to change when one binding is moved, so that no control does two things at once: whatever had
        /// the new control gets the old one. That may in turn be in use by a third, listened to at another time than the
        /// one that moved, which then moves along with it.
        /// </summary>
        /// <param name="index">The binding that was moved.</param>
        /// <returns>Other bindings' places in the list, with the path each gets.</returns>
        public static List<(int index, string path)> Swaps(IList<BindingPath> bindings, int index, string oldPath, string newPath)
        {
            var changes = new List<(int, string)>();
            if (IsUnbound(newPath) || string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase)) return changes;
            var moved = bindings[index];
            var paths = new string[bindings.Count];
            for (int i = 0; i < bindings.Count; i++) paths[i] = bindings[i].path;
            paths[index] = newPath;

            bool Clash(int i, int with, string path) =>
                i != with && bindings[i].family == moved.family && ControlLayout.Shares(bindings[i].action, bindings[with].action) && Overlaps(paths[i], path);

            var displaced = new List<int>();
            for (int i = 0; i < bindings.Count; i++)
                if (Clash(i, index, newPath)) displaced.Add(i);

            foreach (int i in displaced)
            {
                // Half a control can't be swapped for a whole one.
                string give = !IsUnbound(oldPath) && string.Equals(paths[i], newPath, StringComparison.OrdinalIgnoreCase) ? oldPath : "";
                paths[i] = give;
                changes.Add((i, give));
                for (int k = 0; k < bindings.Count; k++)
                {
                    if (k == index || displaced.Contains(k) || !Clash(k, i, give)) continue;
                    paths[k] = ControlLayout.Shares(bindings[k].action, moved.action) ? "" : newPath;
                    changes.Add((k, paths[k]));
                }
            }
            return changes;
        }

        /// <summary>
        /// Every required action that has no working binding in one of the given families.
        /// An action counts as bound if any one plain binding has a path, or any one composite has a
        /// path in every part: a steer composite with no "left" key can't steer left, so it doesn't
        /// count, but a second complete composite (WASD and arrows) still does.
        /// Bindings for actions not in <paramref name="actions"/> are ignored and, if
        /// <paramref name="unknownActions"/> is given, listed there.
        /// </summary>
        public static List<MissingBinding> FindMissing(IEnumerable<ActionRule> actions, IEnumerable<BindingPath> bindings,
            IEnumerable<DeviceFamily> families, List<string> unknownActions = null)
        {
            var known = new Dictionary<string, ActionRule>(StringComparer.Ordinal);
            foreach (var a in actions) known[a.name] = a;

            var byAction = new Dictionary<string, List<BindingPath>>(StringComparer.Ordinal);
            foreach (var b in bindings)
            {
                if (b.action == null || !known.ContainsKey(b.action))
                {
                    if (unknownActions != null && !unknownActions.Contains(b.action ?? "")) unknownActions.Add(b.action ?? "");
                    continue;
                }
                if (!byAction.TryGetValue(b.action, out var list)) byAction[b.action] = list = new List<BindingPath>();
                list.Add(b);
            }

            var missing = new List<MissingBinding>();
            foreach (var family in families)
            {
                foreach (var rule in known.Values)
                {
                    if (!rule.required) continue;
                    byAction.TryGetValue(rule.name, out var list);
                    if (IsBound(list, family, out string emptyParts)) continue;
                    missing.Add(new MissingBinding
                    {
                        action = rule.name,
                        family = family,
                        detail = emptyParts.Length > 0 ? $"{rule.name} {emptyParts} is not bound" : $"{rule.name} is not bound",
                    });
                }
            }
            return missing;
        }

        /// <summary>True if the action has a working binding in this family. If not, names the empty composite parts, if any.</summary>
        static bool IsBound(List<BindingPath> list, DeviceFamily family, out string emptyParts)
        {
            emptyParts = "";
            if (list == null) return false;

            var compositeComplete = new Dictionary<int, bool>();
            var empty = new List<string>();
            foreach (var b in list)
            {
                if (b.family != family) continue;
                bool unbound = IsUnbound(b.path);
                if (b.composite < 0)
                {
                    if (!unbound) return true;
                    continue;
                }
                compositeComplete.TryGetValue(b.composite, out bool soFar);
                bool firstPart = !compositeComplete.ContainsKey(b.composite);
                compositeComplete[b.composite] = (firstPart || soFar) && !unbound;
                if (unbound && !string.IsNullOrEmpty(b.part) && !empty.Contains(b.part)) empty.Add(b.part);
            }
            foreach (var complete in compositeComplete.Values)
                if (complete) return true;
            emptyParts = string.Join(" and ", empty);
            return false;
        }

        /// <summary>
        /// A GUID that is the same on every run for the same key. Bindings built in code get a
        /// random ID otherwise, and the Input System matches saved overrides to bindings by ID only,
        /// so random IDs would silently drop every saved rebind on the next launch.
        /// </summary>
        public static Guid StableId(string key)
        {
            using (var md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes("downhill-binding:" + key));
                return new Guid(hash);
            }
        }
    }
}
