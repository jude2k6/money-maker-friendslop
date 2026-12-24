using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// What a player may be called. Names come from other people's machines, so the host cleans every one before
    /// anyone else sees it.
    /// </summary>
    public static class PlayerNames
    {
        /// <summary>In UTF-16 units, as in string.Length. A rare letter that takes two counts as two.</summary>
        public const int MaxLength = 16;

        static readonly Regex tag = new Regex("<[^<>]*>"), usual = new Regex("^PLAYER ?[0-9]+$");
        // Letters and symbols to Unicode, but nothing to look at.
        const string Invisible = "\u115F\u1160\u2800\u3164\uFFA0";

        /// <summary>What someone without a name is called.</summary>
        public static string Default(int id) => $"Player {id + 1}";

        /// <summary>
        /// The name without rich text tags, control characters or anything else that can't be seen, and cut to length.
        /// Empty if that leaves no letter or digit.
        /// </summary>
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            // Unseen characters go first, or one inside a tag would hide it.
            var seen = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (char.IsHighSurrogate(c) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1]))
                {
                    if (!Unseen(CharUnicodeInfo.GetUnicodeCategory(name, i))) seen.Append(c).Append(name[i + 1]);
                    i++;
                }
                else if (char.IsWhiteSpace(c) || Invisible.IndexOf(c) >= 0) seen.Append(' ');
                else if (!Unseen(CharUnicodeInfo.GetUnicodeCategory(c))) seen.Append(c);
            }

            // Taking one tag out can make another of what was round it.
            string text = seen.ToString(), before;
            do
            {
                before = text;
                text = tag.Replace(text, "");
            }
            while (text != before);
            text = text.Replace("<", "").Replace(">", "");
            text = Cut(string.Join(" ", text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)), MaxLength);
            for (int i = 0; i < text.Length; i++) if (char.IsLetterOrDigit(text, i)) return text;
            return "";
        }

        /// <summary>
        /// What to call this player: the name they asked for, their usual one if there's nothing left of it, or the
        /// name with a number behind it if someone has it already. Nobody can pass for another "Player 2" either.
        /// </summary>
        public static string Pick(string asked, int id, IEnumerable<string> others)
        {
            string name = Clean(asked), own = Default(id);
            if (name.Length == 0) return own;
            var taken = new HashSet<string>(others.Select(Key));
            bool Free(string n) => !taken.Contains(Key(n)) && (Key(n) == Key(own) || !usual.IsMatch(Key(n)));
            if (Free(name)) return name;
            for (int n = 2; ; n++)
            {
                string number = $" ({n})", numbered = Cut(name, MaxLength - number.Length) + number;
                if (Free(numbered)) return numbered;
            }
        }

        /// <summary>For sending. No name has a line break in it.</summary>
        public static string Pack(IEnumerable<string> names) => string.Join("\n", names);
        public static string[] Unpack(string packed) => string.IsNullOrEmpty(packed) ? new string[0] : packed.Split('\n');

        /// <summary>The same for names that look the same, such as in capitals or in wide letters.</summary>
        static string Key(string name) => name.Normalize(NormalizationForm.FormKC).ToUpperInvariant();

        static string Cut(string text, int length)
        {
            if (text.Length <= length) return text;
            return text.Substring(0, char.IsHighSurrogate(text[length - 1]) ? length - 1 : length).TrimEnd();
        }

        static bool Unseen(UnicodeCategory c) =>
            c == UnicodeCategory.Control || c == UnicodeCategory.Format || c == UnicodeCategory.Surrogate || c == UnicodeCategory.PrivateUse
            || c == UnicodeCategory.OtherNotAssigned || c == UnicodeCategory.LineSeparator || c == UnicodeCategory.ParagraphSeparator;
    }
}
