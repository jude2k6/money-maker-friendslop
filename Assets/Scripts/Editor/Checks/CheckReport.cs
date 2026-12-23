using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Downhill.EditorTools.Checks
{
    /// <summary>How a check went. A Note is a measurement that nothing is claimed about, and Skipped was not checked at all.</summary>
    public enum CheckResult { Fail, Warn, Skipped, Note, Pass }

    /// <summary>
    /// What a round of checks found, and how it reads as text. Plain C#, so it is tested. A check says what it looked
    /// at, never more, and everything but a pass or a note says what to do next.
    /// </summary>
    public sealed class CheckReport
    {
        public sealed class Line
        {
            public CheckResult result;
            public string area, what, detail, todo;
        }

        const int MostExamples = 5;

        public readonly List<Line> lines = new List<Line>();
        /// <summary>Which group of checks is running. Goes in front of each line.</summary>
        public string Area { get; set; } = "";

        public int Count(CheckResult result) => lines.Count(l => l.result == result);

        void Add(CheckResult result, string what, string detail, string todo) =>
            lines.Add(new Line { result = result, area = Area, what = OneLine(what), detail = OneLine(detail), todo = OneLine(todo) });

        public void Pass(string what, string detail = "") => Add(CheckResult.Pass, what, detail, "");
        public void Note(string what, string detail = "") => Add(CheckResult.Note, what, detail, "");
        public void Warn(string what, string detail, string todo) => Add(CheckResult.Warn, what, detail, todo);
        public void Fail(string what, string detail, string todo) => Add(CheckResult.Fail, what, detail, todo);
        /// <summary>Not checked, and why.</summary>
        public void Skip(string what, string why, string todo = "") => Add(CheckResult.Skipped, what, why, todo);

        /// <summary>
        /// One line for a check on many things. Passes only if something was looked at and nothing was wrong, so an
        /// empty list never counts as a pass.
        /// </summary>
        public void Judge(string what, int looked, IReadOnlyCollection<string> wrong, string todo, CheckResult ifWrong = CheckResult.Fail)
        {
            if (wrong.Count > 0) Add(ifWrong, what, Examples(wrong), todo);
            else if (looked == 0) Skip(what, "there was nothing to look at");
            else Pass(what, looked + " checked");
        }

        /// <summary>The first few, and how many more there are.</summary>
        public static string Examples(IEnumerable<string> all)
        {
            var list = all.Distinct().ToList();
            string text = string.Join("; ", list.Take(MostExamples));
            return list.Count > MostExamples ? $"{text}; and {list.Count - MostExamples} more" : text;
        }

        /// <summary>Runs one group of checks. If it breaks, that is reported and the rest carry on.</summary>
        public void Run(string area, Action check)
        {
            Area = area;
            try { check(); }
            catch (Exception e)
            {
                Area = area;
                Broke(e);
            }
        }

        public void Broke(Exception e)
        {
            while (e.InnerException != null && (e is System.Reflection.TargetInvocationException || e is AggregateException)) e = e.InnerException;
            string where = e.StackTrace == null ? "" : e.StackTrace.Split('\n')[0].Trim();
            Fail("This group of checks broke off, so the rest of it was not checked", $"{e.GetType().Name}: {e.Message} {where}",
                "Fix anything else listed first, then run it again. If it stays, the check or the code it calls has a bug");
        }

        public string Summary() =>
            $"{Count(CheckResult.Fail)} failed, {Count(CheckResult.Warn)} warnings, {Count(CheckResult.Skipped)} not checked, {Count(CheckResult.Pass)} passed";

        static readonly (CheckResult result, string title)[] Sections =
        {
            (CheckResult.Fail, "FAILED"), (CheckResult.Warn, "WARNINGS"), (CheckResult.Skipped, "NOT CHECKED"),
            (CheckResult.Note, "MEASURED"), (CheckResult.Pass, "PASSED"),
        };

        /// <summary>The whole report, worst first.</summary>
        public string Text(string title, string footer = "")
        {
            var text = new StringBuilder();
            text.Append(title).Append('\n').Append(Summary()).Append('\n');
            foreach (var (result, heading) in Sections)
            {
                if (Count(result) == 0) continue;
                text.Append('\n').Append(heading).Append('\n');
                foreach (var line in lines.Where(l => l.result == result))
                {
                    text.Append("  [").Append(line.area).Append("] ").Append(line.what);
                    if (line.detail.Length > 0) text.Append(": ").Append(line.detail);
                    text.Append('\n');
                    if (line.todo.Length > 0) text.Append("      -> ").Append(line.todo).Append('\n');
                }
            }
            if (footer.Length > 0) text.Append('\n').Append(footer).Append('\n');
            return text.ToString();
        }

        static string OneLine(string s) => (s ?? "").Replace('\t', ' ').Replace("\r", "").Replace('\n', ' ').Trim();

        // ---------- To and from text, to outlive the scripts being reloaded ----------

        public string Pack() => string.Join("\n", lines.Select(l =>
            string.Join("\t", ((int)l.result).ToString(CultureInfo.InvariantCulture), l.area, l.what, l.detail, l.todo)));

        public static CheckReport Unpack(string packed)
        {
            var report = new CheckReport();
            foreach (string row in (packed ?? "").Split('\n'))
            {
                string[] w = row.Split('\t');
                if (w.Length != 5) continue;
                report.lines.Add(new Line { result = (CheckResult)int.Parse(w[0], CultureInfo.InvariantCulture), area = w[1], what = w[2], detail = w[3], todo = w[4] });
            }
            return report;
        }
    }
}
