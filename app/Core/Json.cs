using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OptiWin.Core
{
    /// <summary>
    /// A small JSON reader and writer, so the app ships as one file with no dependency.
    /// Objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;, whole numbers long,
    /// other numbers double, plus string, bool and null.
    /// </summary>
    public static class Json
    {
        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("JSON text is missing.");
            int i = 0;
            SkipSpace(text, ref i);
            object value = ReadValue(text, ref i);
            SkipSpace(text, ref i);
            if (i != text.Length) throw Error(text, i, "unexpected text after the end");
            return value;
        }

        /// <summary>
        /// Like Parse, but also accepts // and /* */ comments and trailing commas, as found in
        /// settings files people edit by hand (Windows Terminal's, for example).
        /// </summary>
        public static object ParseLenient(string text)
        {
            if (text == null) throw new FormatException("JSON text is missing.");
            var sb = new StringBuilder(text.Length);
            bool inString = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < text.Length) { sb.Append(text[++i]); continue; }
                    if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') { inString = true; sb.Append(c); continue; }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    sb.Append('\n');
                    continue;
                }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? text.Length : end + 1;
                    continue;
                }
                sb.Append(c);
            }
            string cleaned = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @",(\s*[}\]])", "$1");
            return Parse(cleaned);
        }

        public static Dictionary<string, object> ParseObject(string text)
        {
            var result = Parse(text) as Dictionary<string, object>;
            if (result == null) throw new FormatException("Expected a JSON object.");
            return result;
        }

        // ---- typed access ------------------------------------------------------------------

        public static string Str(Dictionary<string, object> o, string key, string fallback = null)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) && v is string ? (string)v : fallback;
        }

        public static bool Bool(Dictionary<string, object> o, string key, bool fallback = false)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) && v is bool ? (bool)v : fallback;
        }

        public static long Long(Dictionary<string, object> o, string key, long fallback = 0)
        {
            object v;
            if (o == null || !o.TryGetValue(key, out v)) return fallback;
            if (v is long) return (long)v;
            if (v is double) return (long)(double)v;
            return fallback;
        }

        public static List<object> List(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) && v is List<object> ? (List<object>)v : new List<object>();
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        }

        // ---- reading -----------------------------------------------------------------------

        private static object ReadValue(string s, ref int i)
        {
            if (i >= s.Length) throw Error(s, i, "unexpected end");
            char c = s[i];
            if (c == '{') return ReadObject(s, ref i);
            if (c == '[') return ReadArray(s, ref i);
            if (c == '"') return ReadString(s, ref i);
            if (c == 't') { Expect(s, ref i, "true"); return true; }
            if (c == 'f') { Expect(s, ref i, "false"); return false; }
            if (c == 'n') { Expect(s, ref i, "null"); return null; }
            if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber(s, ref i);
            throw Error(s, i, "unexpected character '" + c + "'");
        }

        private static Dictionary<string, object> ReadObject(string s, ref int i)
        {
            var result = new Dictionary<string, object>(StringComparer.Ordinal);
            i++;
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return result; }
            while (true)
            {
                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != '"') throw Error(s, i, "expected a property name");
                string key = ReadString(s, ref i);
                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Error(s, i, "expected ':'");
                i++;
                SkipSpace(s, ref i);
                result[key] = ReadValue(s, ref i);
                SkipSpace(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return result; }
                throw Error(s, i, "expected ',' or '}'");
            }
        }

        private static List<object> ReadArray(string s, ref int i)
        {
            var result = new List<object>();
            i++;
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return result; }
            while (true)
            {
                SkipSpace(s, ref i);
                result.Add(ReadValue(s, ref i));
                SkipSpace(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return result; }
                throw Error(s, i, "expected ',' or ']'");
            }
        }

        private static string ReadString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (true)
            {
                if (i >= s.Length) throw Error(s, i, "unterminated string");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw Error(s, i, "unterminated escape");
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
                        if (i + 4 > s.Length) throw Error(s, i, "bad unicode escape");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw Error(s, i, "bad escape '\\" + e + "'");
                }
            }
        }

        private static object ReadNumber(string s, ref int i)
        {
            int start = i;
            bool whole = true;
            if (s[i] == '-') i++;
            while (i < s.Length)
            {
                char c = s[i];
                if (c >= '0' && c <= '9') { i++; continue; }
                if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { whole = false; i++; continue; }
                break;
            }
            string token = s.Substring(start, i - start);
            long asLong;
            if (whole && long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out asLong)) return asLong;
            double asDouble;
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out asDouble)) return asDouble;
            throw Error(s, start, "bad number");
        }

        private static void Expect(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw Error(s, i, "expected " + word);
            i += word.Length;
        }

        private static void SkipSpace(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t' || s[i] == '﻿')) i++;
        }

        private static FormatException Error(string s, int i, string what)
        {
            int line = 1;
            for (int k = 0; k < i && k < s.Length; k++) if (s[k] == '\n') line++;
            return new FormatException("Invalid JSON at line " + line + ": " + what + ".");
        }

        // ---- writing -----------------------------------------------------------------------

        public static string Write(object value)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value, 0);
            return sb.ToString();
        }

        private static void WriteValue(StringBuilder sb, object value, int depth)
        {
            if (value == null) { sb.Append("null"); return; }
            if (value is string) { WriteString(sb, (string)value); return; }
            if (value is bool) { sb.Append((bool)value ? "true" : "false"); return; }
            if (value is int) { sb.Append(((int)value).ToString(CultureInfo.InvariantCulture)); return; }
            if (value is long) { sb.Append(((long)value).ToString(CultureInfo.InvariantCulture)); return; }
            if (value is double) { sb.Append(((double)value).ToString("R", CultureInfo.InvariantCulture)); return; }

            var map = value as Dictionary<string, object>;
            if (map != null)
            {
                if (map.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n");
                int n = 0;
                foreach (var pair in map)
                {
                    Indent(sb, depth + 1);
                    WriteString(sb, pair.Key);
                    sb.Append(": ");
                    WriteValue(sb, pair.Value, depth + 1);
                    sb.Append(++n < map.Count ? ",\n" : "\n");
                }
                Indent(sb, depth);
                sb.Append('}');
                return;
            }

            var list = value as System.Collections.IEnumerable;
            if (list != null)
            {
                var items = new List<object>();
                foreach (object item in list) items.Add(item);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int k = 0; k < items.Count; k++)
                {
                    Indent(sb, depth + 1);
                    WriteValue(sb, items[k], depth + 1);
                    sb.Append(k + 1 < items.Count ? ",\n" : "\n");
                }
                Indent(sb, depth);
                sb.Append(']');
                return;
            }

            throw new NotSupportedException("Cannot write " + value.GetType().Name + " as JSON.");
        }

        private static void Indent(StringBuilder sb, int depth) { sb.Append(' ', depth * 2); }

        private static void WriteString(StringBuilder sb, string s)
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
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
