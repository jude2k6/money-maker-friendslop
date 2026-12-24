using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// This player's career on this machine, as lines of text: totals, and which mountains are in them. No names, tokens
    /// or anything else about anyone. Nothing here throws. A damaged file is moved aside and the copy of the one before
    /// it used; a file from a newer version, or one that can't be opened, is left alone and nothing is recorded.
    /// </summary>
    public sealed class CareerFile
    {
        public const int Version = 1;
        const string Mark = "downhill-career ", Last = "end", Counted = "counted";
        /// <summary>Far more than the file can grow to. Nothing larger is even read.</summary>
        public const int MostBytes = 1 << 18;

        public sealed class Found
        {
            public CareerBook book = new CareerBook();
            /// <summary>What is wrong, as a sentence for the player, or empty.</summary>
            public string problem = "";
            /// <summary>Saving over what is there loses nothing this version could have read.</summary>
            public bool writable = true;
            internal bool damaged;
            internal readonly List<string> unknown = new List<string>(); // kept, for whatever wrote them
        }

        public CareerFile(string path) => Path = path;

        public string Path { get; }
        public string BackupPath => Path + ".bak";
        public string AsidePath => Path + ".unreadable";

        enum State { Missing, Good, Damaged, Newer, Closed }

        public Found Load()
        {
            var state = Read(Path, out var found);
            if (state == State.Good) return found;
            if (state == State.Newer)
                return new Found { writable = false, problem = "Your career totals are from a newer version of the game. They are left as they are, and nothing is added." };
            if (state == State.Closed)
                return new Found { writable = false, problem = "Your career totals can't be opened, so nothing is being added to them." };
            bool copy = Read(BackupPath, out var before) == State.Good;
            var result = copy ? before : new Found();
            result.damaged = state == State.Damaged;
            if (result.damaged)
                result.problem = copy ? "Your career totals were damaged. These are from the copy before." : "Your career totals were damaged, so they start again. The old file is kept beside the new one.";
            return result;
        }

        static State Read(string path, out Found found)
        {
            found = new Found();
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) return Directory.Exists(path) ? State.Closed : State.Missing;
                if (file.Length > MostBytes) return State.Damaged;
                return Parse(File.ReadAllText(path), found);
            }
            catch (Exception e) when (IsFileTrouble(e)) { return State.Closed; }
        }

        static State Parse(string text, Found found)
        {
            var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (lines.Count == 0 || !lines[0].StartsWith(Mark, StringComparison.Ordinal) || !Number(lines[0].Substring(Mark.Length), out long version) || version < 1) return State.Damaged;
            if (version > Version) return State.Newer;
            if (lines[lines.Count - 1] != Last) return State.Damaged; // cut off

            var t = found.book.totals;
            foreach (string line in lines.Skip(1).Take(lines.Count - 2))
            {
                int at = line.IndexOf('=');
                if (at < 0) return State.Damaged;
                string key = line.Substring(0, at), value = line.Substring(at + 1);
                if (key == Counted)
                {
                    var parts = value.Split(':');
                    if (parts.Length != 3 || !ulong.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ulong seed)
                        || !Number(parts[1], out long mountain) || mountain > int.MaxValue || parts[2] != "0" && parts[2] != "1") return State.Damaged;
                    found.book.counted.Add((seed, (int)mountain, parts[2] == "1"));
                    continue;
                }
                if (!Fields.Any(f => f.name == key)) { found.unknown.Add(line); continue; }
                if (!Number(value, out long n)) return State.Damaged;
                Fields.First(f => f.name == key).set(t, n);
            }
            return State.Good;
        }

        /// <summary>A whole number, not below zero.</summary>
        static bool Number(string s, out long n) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);

        // The names are what is in the file, so they never change.
        static readonly (string name, Func<CareerTotals, long> get, Action<CareerTotals, long> set)[] Fields =
        {
            ("mountains", t => t.mountains, (t, n) => t.mountains = n),
            ("seasons", t => t.seasons, (t, n) => t.seasons = n),
            ("endless", t => t.endless, (t, n) => t.endless = n),
            ("dollars", t => t.dollars, (t, n) => t.dollars = n),
            ("bestPayday", t => t.bestPayday, (t, n) => t.bestPayday = n),
            ("items", t => t.items, (t, n) => t.items = n),
            ("cargoValue", t => t.cargoValue, (t, n) => t.cargoValue = n),
            ("stunts", t => t.stunts, (t, n) => t.stunts = n),
            ("wrecks", t => t.wrecks, (t, n) => t.wrecks = n),
            ("worstCrash", t => t.worstCrash, (t, n) => t.worstCrash = n),
        };

        /// <summary>
        /// Reads the file afresh, lets the change be made and writes it, so that two games on one machine don't undo
        /// each other. The new file is written beside the old and swapped in, and the old one becomes the backup.
        /// </summary>
        /// <param name="change">False if there turned out to be nothing to change.</param>
        /// <returns>What went wrong, or null.</returns>
        public string Update(Func<CareerBook, bool> change)
        {
            var found = Load();
            if (!found.writable) return found.problem;
            if (!change(found.book)) return null;

            var text = new StringBuilder().Append(Mark).Append(Version).Append('\n');
            foreach (var (name, get, _) in Fields) text.Append(name).Append('=').Append(get(found.book.totals).ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (string line in found.unknown) text.Append(line).Append('\n');
            foreach (var (seed, mountain, finished) in found.book.counted)
                text.Append(Counted).Append('=').Append(seed.ToString(CultureInfo.InvariantCulture)).Append(':').Append(mountain.ToString(CultureInfo.InvariantCulture)).Append(finished ? ":1\n" : ":0\n");
            text.Append(Last).Append('\n');

            string temp = Path + ".tmp";
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                File.WriteAllText(temp, text.ToString());
                if (found.damaged)
                {
                    // Not into the backup, which may be the only good one.
                    if (File.Exists(AsidePath)) File.Delete(AsidePath);
                    File.Move(Path, AsidePath);
                }
                if (File.Exists(Path)) File.Replace(temp, Path, BackupPath);
                else File.Move(temp, Path);
                return null;
            }
            catch (Exception e) when (IsFileTrouble(e)) { return e.Message; }
        }

        static bool IsFileTrouble(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is System.Security.SecurityException;
    }
}
