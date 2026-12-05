using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Windit.Json
{
    /// <summary>
    /// Minimal JSON reader for Windows Phone 8.1 Silverlight (C# 5, no NuGet).
    /// Produces Dictionary&lt;string,object&gt;, List&lt;object&gt;, string, double,
    /// bool and null. Sufficient for the Windit JSON API and for the JSONL log
    /// format written by AppLog. Parsing never throws on malformed input: it
    /// stops and returns what it has read so far.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }
            int pos = 0;
            object value = ParseValue(json, ref pos);
            return value;
        }

        // ---------------------------------------------------------------- parsing

        private static object ParseValue(string s, ref int pos)
        {
            SkipWhitespace(s, ref pos);
            if (pos >= s.Length)
            {
                return null;
            }
            char c = s[pos];
            if (c == '{')
            {
                return ParseObject(s, ref pos);
            }
            if (c == '[')
            {
                return ParseArray(s, ref pos);
            }
            if (c == '"')
            {
                return ParseString(s, ref pos);
            }
            if (c == 't' || c == 'f' || c == 'n' || c == '-' || (c >= '0' && c <= '9'))
            {
                return ParseLiteral(s, ref pos);
            }
            pos++;
            return null;
        }

        private static Dictionary<string, object> ParseObject(string s, ref int pos)
        {
            var result = new Dictionary<string, object>();
            pos++; // '{'
            while (true)
            {
                SkipWhitespace(s, ref pos);
                if (pos >= s.Length)
                {
                    return result;
                }
                if (s[pos] == '}')
                {
                    pos++;
                    return result;
                }
                if (s[pos] != '"')
                {
                    return result;
                }
                string key = ParseString(s, ref pos);
                SkipWhitespace(s, ref pos);
                if (pos >= s.Length || s[pos] != ':')
                {
                    return result;
                }
                pos++;
                object value = ParseValue(s, ref pos);
                result[key] = value;
                SkipWhitespace(s, ref pos);
                if (pos >= s.Length)
                {
                    return result;
                }
                if (s[pos] == ',')
                {
                    pos++;
                    continue;
                }
                if (s[pos] == '}')
                {
                    pos++;
                    return result;
                }
                return result;
            }
        }

        private static List<object> ParseArray(string s, ref int pos)
        {
            var result = new List<object>();
            pos++; // '['
            while (true)
            {
                SkipWhitespace(s, ref pos);
                if (pos >= s.Length)
                {
                    return result;
                }
                if (s[pos] == ']')
                {
                    pos++;
                    return result;
                }
                object value = ParseValue(s, ref pos);
                result.Add(value);
                SkipWhitespace(s, ref pos);
                if (pos >= s.Length)
                {
                    return result;
                }
                if (s[pos] == ',')
                {
                    pos++;
                    continue;
                }
                if (s[pos] == ']')
                {
                    pos++;
                    return result;
                }
                return result;
            }
        }

        private static string ParseString(string s, ref int pos)
        {
            var sb = new StringBuilder();
            pos++; // opening quote
            while (pos < s.Length)
            {
                char c = s[pos];
                if (c == '"')
                {
                    pos++;
                    return sb.ToString();
                }
                if (c == '\\')
                {
                    pos++;
                    if (pos >= s.Length)
                    {
                        break;
                    }
                    char e = s[pos];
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
                            if (pos + 4 < s.Length)
                            {
                                string hex = s.Substring(pos + 1, 4);
                                int code;
                                if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                {
                                    sb.Append((char)code);
                                }
                                pos += 4;
                            }
                            break;
                        default:
                            sb.Append(e);
                            break;
                    }
                    pos++;
                }
                else
                {
                    sb.Append(c);
                    pos++;
                }
            }
            return sb.ToString();
        }

        private static object ParseLiteral(string s, ref int pos)
        {
            int start = pos;
            while (pos < s.Length)
            {
                char c = s[pos];
                if (c == ',' || c == '}' || c == ']' || c == ' ' || c == '\t' || c == '\r' || c == '\n')
                {
                    break;
                }
                pos++;
            }
            string token = s.Substring(start, pos - start);
            if (token == "true")
            {
                return true;
            }
            if (token == "false")
            {
                return false;
            }
            if (token == "null")
            {
                return null;
            }
            double d;
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            {
                return d;
            }
            return null;
        }

        private static void SkipWhitespace(string s, ref int pos)
        {
            while (pos < s.Length && (s[pos] == ' ' || s[pos] == '\t' || s[pos] == '\r' || s[pos] == '\n'))
            {
                pos++;
            }
        }

        // ---------------------------------------------------------------- writing

        /// <summary>Serializes Dictionary/List/primitives to compact JSON.
        /// Never throws: unknown types are written as their ToString() value.</summary>
        public static string Serialize(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, object value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }
            if (value is string)
            {
                WriteString(sb, (string)value);
                return;
            }
            if (value is bool)
            {
                sb.Append((bool)value ? "true" : "false");
                return;
            }
            if (value is double || value is float)
            {
                // round-trip format: the default general format (G15) silently
                // truncates to 15 significant digits, corrupting values with 16+
                // digits on a Parse -> Serialize -> Parse round-trip
                double number = value is double ? (double)value : (double)(float)value;
                // NaN/Infinity are not valid JSON (RFC 8259 has no such literals):
                // emit null so standard JSON readers can parse the output
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    sb.Append("null");
                    return;
                }
                sb.Append(number.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (value is int || value is long || value is short || value is byte || value is decimal)
            {
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }
            var dict = value as IDictionary<string, object>;
            if (dict != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> pair in dict)
                {
                    if (!first)
                    {
                        sb.Append(',');
                    }
                    first = false;
                    WriteString(sb, pair.Key);
                    sb.Append(':');
                    Write(sb, pair.Value);
                }
                sb.Append('}');
                return;
            }
            var list = value as IEnumerable;
            if (list != null && !(value is string))
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in list)
                {
                    if (!first)
                    {
                        sb.Append(',');
                    }
                    first = false;
                    Write(sb, item);
                }
                sb.Append(']');
                return;
            }
            WriteString(sb, value.ToString());
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }
    }

    /// <summary>Convenience accessors over MiniJson parse results.</summary>
    public static class J
    {
        public static Dictionary<string, object> Obj(object value)
        {
            return value as Dictionary<string, object>;
        }

        public static List<object> Arr(object value)
        {
            var list = value as List<object>;
            return list ?? new List<object>();
        }

        /// <summary>Navigates a dotted path, e.g. J.Get(node, "data.children").</summary>
        public static object Get(object node, string path)
        {
            object current = node;
            string[] parts = path.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                var dict = current as Dictionary<string, object>;
                if (dict == null)
                {
                    return null;
                }
                if (!dict.TryGetValue(parts[i], out current))
                {
                    return null;
                }
            }
            return current;
        }

        public static string Str(object node, string path, string fallback)
        {
            object v = Get(node, path);
            if (v == null)
            {
                return fallback;
            }
            if (v is string)
            {
                return (string)v;
            }
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static double Num(object node, string path, double fallback)
        {
            object v = Get(node, path);
            if (v is double)
            {
                return (double)v;
            }
            if (v is int)
            {
                return (int)v;
            }
            if (v is bool)
            {
                return (bool)v ? 1 : 0;
            }
            return fallback;
        }

        public static int Int(object node, string path, int fallback)
        {
            return (int)Math.Round(Num(node, path, fallback));
        }

        public static bool Bool(object node, string path, bool fallback)
        {
            object v = Get(node, path);
            if (v is bool)
            {
                return (bool)v;
            }
            return fallback;
        }

        /// <summary>Decodes a Windit markdown/HTML-ish field into readable text.</summary>
        public static string Text(object node, string path)
        {
            string s = Str(node, path, null);
            return s;
        }
    }
}