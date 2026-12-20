using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace TranscodeStudio.Services
{
    /// <summary>
    /// 极简 JSON：手写解析 + 反射序列化，够读写 i18n、settings、presets 三个文件。
    /// 不引第三方包，绿色版才不会多出一堆 dll。
    /// </summary>
    public static class Json
    {
        // ---------------- 解析 ----------------

        public static object Parse(string text)
        {
            if (text == null)
                throw new ArgumentNullException("text");

            var index = 0;
            var value = ParseValue(text, ref index);
            SkipWhite(text, ref index);
            return value;
        }

        public static Dictionary<string, object> ParseObject(string text)
        {
            return Parse(text) as Dictionary<string, object>
                   ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }

        private static object ParseValue(string s, ref int i)
        {
            SkipWhite(s, ref i);
            if (i >= s.Length)
                throw new FormatException("JSON 意外结束");

            var c = s[i];
            switch (c)
            {
                case '{': return ParseObj(s, ref i);
                case '[': return ParseArr(s, ref i);
                case '"': return ParseString(s, ref i);
                case 't': Expect(s, ref i, "true"); return true;
                case 'f': Expect(s, ref i, "false"); return false;
                case 'n': Expect(s, ref i, "null"); return null;
                default: return ParseNumber(s, ref i);
            }
        }

        private static Dictionary<string, object> ParseObj(string s, ref int i)
        {
            var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++; // {
            SkipWhite(s, ref i);

            while (i < s.Length && s[i] != '}')
            {
                SkipWhite(s, ref i);
                if (s[i] != '"')
                    throw new FormatException("JSON 对象键必须是字符串 @" + i);

                var key = ParseString(s, ref i);
                SkipWhite(s, ref i);

                if (i >= s.Length || s[i] != ':')
                    throw new FormatException("JSON 缺少冒号 @" + i);

                i++;
                map[key] = ParseValue(s, ref i);
                SkipWhite(s, ref i);

                if (i < s.Length && s[i] == ',')
                {
                    i++;
                    continue;
                }

                break;
            }

            if (i >= s.Length || s[i] != '}')
                throw new FormatException("JSON 对象未闭合 @" + i);

            i++;
            return map;
        }

        private static List<object> ParseArr(string s, ref int i)
        {
            var list = new List<object>();
            i++; // [
            SkipWhite(s, ref i);

            while (i < s.Length && s[i] != ']')
            {
                list.Add(ParseValue(s, ref i));
                SkipWhite(s, ref i);

                if (i < s.Length && s[i] == ',')
                {
                    i++;
                    continue;
                }

                break;
            }

            if (i >= s.Length || s[i] != ']')
                throw new FormatException("JSON 数组未闭合 @" + i);

            i++;
            return list;
        }

        private static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // "

            while (i < s.Length)
            {
                var c = s[i++];

                if (c == '"')
                    return sb.ToString();

                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                if (i >= s.Length)
                    break;

                var esc = s[i++];
                switch (esc)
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
                        if (i + 4 <= s.Length &&
                            int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default:
                        sb.Append(esc);
                        break;
                }
            }

            throw new FormatException("JSON 字符串未闭合");
        }

        private static double ParseNumber(string s, ref int i)
        {
            var start = i;

            while (i < s.Length && "+-.0123456789eE".IndexOf(s[i]) >= 0)
                i++;

            var text = s.Substring(start, i - start);

            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw new FormatException("JSON 数字不合法：" + text);

            return value;
        }

        private static void Expect(string s, ref int i, string literal)
        {
            if (i + literal.Length > s.Length || string.CompareOrdinal(s, i, literal, 0, literal.Length) != 0)
                throw new FormatException("JSON 字面量不合法 @" + i);

            i += literal.Length;
        }

        private static void SkipWhite(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n'))
                i++;
        }

        // ---------------- 序列化 ----------------

        public static string Serialize(object value, bool indented = true)
        {
            var sb = new StringBuilder();
            Write(sb, value, indented, 0);
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, object value, bool indented, int depth)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            if (value is string text)
            {
                WriteString(sb, text);
                return;
            }

            if (value is bool flag)
            {
                sb.Append(flag ? "true" : "false");
                return;
            }

            if (value is Enum)
            {
                WriteString(sb, value.ToString());
                return;
            }

            if (value is int || value is long || value is short || value is byte ||
                value is double || value is float || value is decimal)
            {
                var d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                sb.Append(d.ToString("0.###", CultureInfo.InvariantCulture));
                return;
            }

            if (value is IDictionary<string, object> map)
            {
                WriteObject(sb, map, indented, depth);
                return;
            }

            if (value is IEnumerable sequence)
            {
                WriteArray(sb, sequence, indented, depth);
                return;
            }

            // 普通对象：按 public 属性反射
            var props = value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
            var bag = new List<KeyValuePair<string, object>>();

            foreach (var p in props)
            {
                if (!p.CanRead || p.GetIndexParameters().Length > 0)
                    continue;

                if (HasJsonIgnore(p))
                    continue;

                bag.Add(new KeyValuePair<string, object>(Camel(p.Name), p.GetValue(value, null)));
            }

            WritePairs(sb, bag, indented, depth);
        }

        private static void WriteObject(StringBuilder sb, IDictionary<string, object> map, bool indented, int depth)
        {
            var bag = new List<KeyValuePair<string, object>>();
            foreach (var kv in map)
                bag.Add(new KeyValuePair<string, object>(kv.Key, kv.Value));

            WritePairs(sb, bag, indented, depth);
        }

        private static void WritePairs(StringBuilder sb, List<KeyValuePair<string, object>> bag, bool indented, int depth)
        {
            sb.Append('{');

            for (var n = 0; n < bag.Count; n++)
            {
                if (n > 0)
                    sb.Append(',');

                if (indented)
                    sb.Append('\n').Append(' ', (depth + 1) * 2);

                WriteString(sb, bag[n].Key);
                sb.Append(indented ? ": " : ":");
                Write(sb, bag[n].Value, indented, depth + 1);
            }

            if (indented && bag.Count > 0)
                sb.Append('\n').Append(' ', depth * 2);

            sb.Append('}');
        }

        private static void WriteArray(StringBuilder sb, IEnumerable sequence, bool indented, int depth)
        {
            var items = new List<object>();
            foreach (var item in sequence)
                items.Add(item);

            sb.Append('[');

            for (var n = 0; n < items.Count; n++)
            {
                if (n > 0)
                    sb.Append(',');

                if (indented)
                    sb.Append('\n').Append(' ', (depth + 1) * 2);

                Write(sb, items[n], indented, depth + 1);
            }

            if (indented && items.Count > 0)
                sb.Append('\n').Append(' ', depth * 2);

            sb.Append(']');
        }

        private static void WriteString(StringBuilder sb, string text)
        {
            sb.Append('"');

            foreach (var c in text)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }

            sb.Append('"');
        }

        private static bool HasJsonIgnore(PropertyInfo p)
        {
            foreach (var attr in p.GetCustomAttributes(true))
            {
                if (attr.GetType().Name == "JsonIgnoreAttribute")
                    return true;
            }

            return false;
        }

        private static string Camel(string name)
        {
            if (string.IsNullOrEmpty(name) || !char.IsUpper(name[0]))
                return name;

            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        // ---------------- 反序列化 ----------------

        /// <summary>把解析出来的字典灌进对象，属性名不区分大小写，未知键忽略。</summary>
        public static void Populate(object target, IDictionary<string, object> source)
        {
            if (target == null || source == null)
                return;

            var props = target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);

            foreach (var p in props)
            {
                if (!p.CanWrite || p.GetIndexParameters().Length > 0)
                    continue;

                object raw;
                if (!source.TryGetValue(p.Name, out raw))
                    continue;

                var converted = ConvertTo(raw, p.PropertyType);
                if (converted == null && p.PropertyType.IsValueType)
                    continue;

                try
                {
                    p.SetValue(target, converted, null);
                }
                catch
                {
                    // 单条脏数据不要让整个文件作废
                }
            }
        }

        private static object ConvertTo(object raw, Type type)
        {
            if (raw == null)
                return null;

            // 可空枚举 / 可空数值
            var underlying = Nullable.GetUnderlyingType(type);
            var target = underlying ?? type;

            if (target == typeof(string))
                return raw as string ?? Convert.ToString(raw, CultureInfo.InvariantCulture);

            if (target == typeof(bool))
            {
                if (raw is bool b)
                    return b;
                bool parsed;
                return bool.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out parsed) ? parsed : (object)null;
            }

            if (target.IsEnum)
            {
                if (raw is string name)
                {
                    try
                    {
                        return Enum.Parse(target, name, true);
                    }
                    catch
                    {
                        return null;
                    }
                }

                return Enum.ToObject(target, Convert.ToInt64(raw, CultureInfo.InvariantCulture));
            }

            if (target == typeof(int) || target == typeof(long) || target == typeof(short))
            {
                var d = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                return Convert.ChangeType(d, target, CultureInfo.InvariantCulture);
            }

            if (target == typeof(double) || target == typeof(float) || target == typeof(decimal))
            {
                var d = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                return Convert.ChangeType(d, target, CultureInfo.InvariantCulture);
            }

            return null;
        }
    }
}
