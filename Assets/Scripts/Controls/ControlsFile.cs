using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Downhill.Controls
{
    /// <summary>
    /// The on-disk format of the saved controls: a small versioned JSON envelope holding one
    /// Input System override string (from <c>SaveBindingOverridesAsJson</c>) per player profile.
    /// <code>{"format":"downhill-controls","version":1,"profiles":{"P1":"{...}","P2":"","Online":"{...}"}}</code>
    /// Free of UnityEngine so the parsing and version checks can be tested outside the editor.
    /// Anything unexpected is reported rather than thrown, so a bad file can never break input.
    /// </summary>
    public static class ControlsFile
    {
        public const string Format = "downhill-controls";

        /// <summary>Bump when the layout of the file or the binding IDs change incompatibly.</summary>
        public const int CurrentVersion = 1;

        public enum Result { Ok, Empty, Corrupt, WrongFormat, TooNew, TooOld }

        public static string Write(IEnumerable<KeyValuePair<string, string>> profiles)
        {
            var sb = new StringBuilder();
            sb.Append("{\"format\":");
            AppendString(sb, Format);
            sb.Append(",\"version\":").Append(CurrentVersion.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"profiles\":{");
            bool first = true;
            foreach (var kv in profiles)
            {
                if (!first) sb.Append(',');
                first = false;
                AppendString(sb, kv.Key);
                sb.Append(':');
                AppendString(sb, kv.Value ?? "");
            }
            sb.Append("}}\n");
            return sb.ToString();
        }

        /// <summary>
        /// Parse a saved file. On anything but <see cref="Result.Ok"/>, <paramref name="profiles"/>
        /// is empty and <paramref name="problem"/> says why, for the log.
        /// </summary>
        public static Result Read(string text, out Dictionary<string, string> profiles, out string problem)
        {
            profiles = new Dictionary<string, string>(StringComparer.Ordinal);
            problem = "";
            if (string.IsNullOrWhiteSpace(text)) { problem = "the file is empty"; return Result.Empty; }

            object root;
            try { root = new Parser(text).ParseDocument(); }
            catch (FormatException e) { problem = "not valid JSON: " + e.Message; return Result.Corrupt; }

            if (!(root is Dictionary<string, object> obj)) { problem = "the top level is not a JSON object"; return Result.Corrupt; }
            if (!obj.TryGetValue("format", out var format) || !(format is string f) || f != Format)
            {
                problem = "it is not a Downhill controls file";
                return Result.WrongFormat;
            }
            if (!obj.TryGetValue("version", out var versionValue) || !(versionValue is double v) || v != Math.Floor(v))
            {
                problem = "it has no valid version number";
                return Result.Corrupt;
            }
            if (v > CurrentVersion) { problem = $"it is version {v}, newer than this build understands ({CurrentVersion})"; return Result.TooNew; }
            if (v < CurrentVersion) { problem = $"it is version {v}, from before binding IDs were fixed (now {CurrentVersion})"; return Result.TooOld; }

            if (!obj.TryGetValue("profiles", out var p) || !(p is Dictionary<string, object> map))
            {
                problem = "it has no profiles object";
                return Result.Corrupt;
            }
            foreach (var kv in map)
            {
                if (!(kv.Value is string json))
                {
                    profiles.Clear();
                    problem = $"profile '{kv.Key}' is not a string";
                    return Result.Corrupt;
                }
                profiles[kv.Key] = json;
            }
            return Result.Ok;
        }

        static void AppendString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        /// <summary>
        /// Minimal strict JSON reader: objects, arrays, strings, numbers, true, false, null.
        /// Objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;, numbers double.
        /// Throws FormatException on anything malformed, including trailing junk.
        /// </summary>
        sealed class Parser
        {
            readonly string s;
            int i;
            int depth;

            public Parser(string text) { s = text; }

            public object ParseDocument()
            {
                object v = ParseValue();
                SkipWhitespace();
                if (i != s.Length) throw Error("unexpected text after the end");
                return v;
            }

            object ParseValue()
            {
                SkipWhitespace();
                if (i >= s.Length) throw Error("unexpected end");
                char c = s[i];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
                if (Literal("true")) return true;
                if (Literal("false")) return false;
                if (Literal("null")) return null;
                throw Error($"unexpected '{c}'");
            }

            Dictionary<string, object> ParseObject()
            {
                if (++depth > 64) throw Error("nested too deeply");
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                i++; // {
                SkipWhitespace();
                if (Peek() == '}') { i++; depth--; return result; }
                while (true)
                {
                    SkipWhitespace();
                    if (Peek() != '"') throw Error("expected a key");
                    string key = ParseString();
                    SkipWhitespace();
                    Expect(':');
                    result[key] = ParseValue();
                    SkipWhitespace();
                    if (Peek() == ',') { i++; continue; }
                    Expect('}');
                    depth--;
                    return result;
                }
            }

            List<object> ParseArray()
            {
                if (++depth > 64) throw Error("nested too deeply");
                var result = new List<object>();
                i++; // [
                SkipWhitespace();
                if (Peek() == ']') { i++; depth--; return result; }
                while (true)
                {
                    result.Add(ParseValue());
                    SkipWhitespace();
                    if (Peek() == ',') { i++; continue; }
                    Expect(']');
                    depth--;
                    return result;
                }
            }

            string ParseString()
            {
                var sb = new StringBuilder();
                i++; // opening quote
                while (true)
                {
                    if (i >= s.Length) throw Error("unterminated string");
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c < 0x20) throw Error("control character in string");
                    if (c != '\\') { sb.Append(c); continue; }
                    if (i >= s.Length) throw Error("unterminated escape");
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length ||
                                !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                throw Error("bad \\u escape");
                            sb.Append((char)code);
                            i += 4;
                            break;
                        default: throw Error($"bad escape '\\{e}'");
                    }
                }
            }

            double ParseNumber()
            {
                int start = i;
                if (Peek() == '-') i++;
                while (i < s.Length && "0123456789.eE+-".IndexOf(s[i]) >= 0) i++;
                if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    throw Error("bad number");
                return d;
            }

            bool Literal(string word)
            {
                if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
                i += word.Length;
                return true;
            }

            void Expect(char c)
            {
                if (Peek() != c) throw Error($"expected '{c}'");
                i++;
            }

            char Peek() => i < s.Length ? s[i] : '\0';

            void SkipWhitespace()
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
            }

            FormatException Error(string what) => new FormatException($"{what} at character {i}");
        }
    }
}
