using System.Globalization;
using System.Text;

namespace RemoteControls.Gui.Core;

public sealed class TomlParseException : Exception
{
    public TomlParseException(string message) : base(message) { }
}

/// <summary>覆盖 config.toml 所需的 TOML 读写子集（字符串/整数/浮点/布尔/数组/内联表/多层表）。</summary>
public static class Toml
{
    public static Dictionary<string, object?> Parse(string text)
    {
        var p = new Parser(text ?? "");
        return p.ParseDocument();
    }

    public static Dictionary<string, object?> Flatten(Dictionary<string, object?> nested)
    {
        var result = new Dictionary<string, object?>();
        FlattenInto(nested, result);
        return result;
    }

    private static void FlattenInto(Dictionary<string, object?> src, Dictionary<string, object?> dst)
    {
        foreach (var kv in src)
        {
            if (kv.Value is Dictionary<string, object?> d) FlattenInto(d, dst);
            else dst[kv.Key] = kv.Value;
        }
    }

    private sealed class Parser
    {
        private readonly string _s;
        private int _i;
        private int _line = 1;
        private readonly Dictionary<string, object?> _root = new();
        private Dictionary<string, object?> _current;

        public Parser(string s)
        {
            _s = s.Length > 0 && s[0] == '\uFEFF' ? s[1..] : s;
            _current = _root;
        }

        private bool Eof => _i >= _s.Length;
        private char Cur => _s[_i];
        private char Peek(int n = 1) => _i + n < _s.Length ? _s[_i + n] : '\0';

        private TomlParseException Err(string msg) => new($"{msg} (line {_line})");

        private void Advance()
        {
            if (_s[_i] == '\n') _line++;
            _i++;
        }

        private void SkipInlineWs()
        {
            while (!Eof && (Cur == ' ' || Cur == '\t')) _i++;
        }

        private void SkipComment()
        {
            if (!Eof && Cur == '#') while (!Eof && Cur != '\n') _i++;
        }

        private void SkipWsCommentsNewlines()
        {
            while (!Eof)
            {
                if (Cur is ' ' or '\t' or '\r' or '\n') Advance();
                else if (Cur == '#') SkipComment();
                else break;
            }
        }

        private void SkipToLineEnd()
        {
            SkipInlineWs();
            SkipComment();
            if (!Eof && Cur == '\r') _i++;
            if (!Eof && Cur == '\n') Advance();
            else if (!Eof) throw Err("expected newline");
        }

        public Dictionary<string, object?> ParseDocument()
        {
            while (!Eof)
            {
                SkipWsCommentsNewlines();
                if (Eof) break;
                if (Cur == '[')
                {
                    ParseTableHeader();
                    continue;
                }
                ParseKeyValue(_current, atRootStatement: true);
                SkipToLineEnd();
            }
            return _root;
        }

        private void ParseTableHeader()
        {
            _i++; // [
            bool isArray = !Eof && Cur == '[';
            if (isArray) _i++;
            SkipInlineWs();
            var path = ParseKeyPath();
            SkipInlineWs();
            if (Eof || Cur != ']') throw Err("表头缺少 ']'");
            _i++;
            if (isArray)
            {
                if (Eof || Cur != ']') throw Err("数组表头缺少 ']]'");
                _i++;
            }
            SkipToLineEnd();
            if (path.Count == 0) throw Err("空表名");
            if (isArray)
            {
                var parent = EnsureTable(_root, path.Take(path.Count - 1).ToList());
                var key = path[^1];
                var item = new Dictionary<string, object?>();
                if (parent.TryGetValue(key, out var existing) && existing is List<object?> list) list.Add(item);
                else parent[key] = new List<object?> { item };
                _current = item;
                return;
            }
            _current = EnsureTable(_root, path);
        }

        private static Dictionary<string, object?> EnsureTable(Dictionary<string, object?> root, List<string> path)
        {
            var cur = root;
            foreach (var k in path)
            {
                if (cur.TryGetValue(k, out var existing))
                {
                    if (existing is Dictionary<string, object?> d) cur = d;
                    else throw new TomlParseException($"键 {k} 已被定义为非表值");
                }
                else
                {
                    var d = new Dictionary<string, object?>();
                    cur[k] = d;
                    cur = d;
                }
            }
            return cur;
        }

        private List<string> ParseKeyPath(char stopAt = '=')
        {
            var parts = new List<string>();
            while (true)
            {
                SkipInlineWs();
                if (Eof) throw Err("缺少键名");
                string part;
                if (Cur == '"') part = ParseBasicString();
                else if (Cur == '\'') part = ParseLiteralString();
                else
                {
                    var sb = new StringBuilder();
                    while (!Eof && (char.IsLetterOrDigit(Cur) || Cur is '_' or '-')) { sb.Append(Cur); _i++; }
                    if (sb.Length == 0) throw Err($"遇到意外字符 '{Cur}'");
                    part = sb.ToString();
                }
                parts.Add(part);
                SkipInlineWs();
                if (!Eof && Cur == '.') { _i++; continue; }
                break;
            }
            return parts;
        }

        private void ParseKeyValue(Dictionary<string, object?> table, bool atRootStatement)
        {
            var path = ParseKeyPath();
            SkipInlineWs();
            if (Eof || Cur != '=') throw Err("缺少 '='");
            _i++;
            SkipInlineWs();
            var value = ParseValue();
            if (path.Count == 0) throw Err("空键名");
            var target = table;
            for (int k = 0; k < path.Count - 1; k++)
            {
                var key = path[k];
                if (target.TryGetValue(key, out var ex) && ex is Dictionary<string, object?> d) target = d;
                else
                {
                    var nd = new Dictionary<string, object?>();
                    target[key] = nd;
                    target = nd;
                }
            }
            target[path[^1]] = value;
        }

        private object? ParseValue()
        {
            if (Eof) throw Err("缺少值");
            if (Cur == '"')
            {
                if (Peek() == '"' && Peek(2) == '"') return ParseMultilineBasic();
                return ParseBasicString();
            }
            if (Cur == '\'')
            {
                if (Peek() == '\'' && Peek(2) == '\'') return ParseMultilineLiteral();
                return ParseLiteralString();
            }
            if (Cur == '[') return ParseArray();
            if (Cur == '{') return ParseInlineTable();
            return ParseBareValue();
        }

        private string ParseBasicString()
        {
            _i++; // opening quote
            var sb = new StringBuilder();
            while (!Eof)
            {
                var c = Cur;
                if (c == '"') { _i++; return sb.ToString(); }
                if (c == '\n' || c == '\r') throw Err("字符串未闭合");
                if (c == '\\')
                {
                    _i++;
                    if (Eof) throw Err("转义不完整");
                    var e = Cur;
                    switch (e)
                    {
                        case '"': sb.Append('"'); _i++; break;
                        case '\\': sb.Append('\\'); _i++; break;
                        case 'b': sb.Append('\b'); _i++; break;
                        case 't': sb.Append('\t'); _i++; break;
                        case 'n': sb.Append('\n'); _i++; break;
                        case 'f': sb.Append('\f'); _i++; break;
                        case 'r': sb.Append('\r'); _i++; break;
                        case 'u':
                            _i++;
                            sb.Append(ReadUnicode(4));
                            break;
                        case 'U':
                            _i++;
                            sb.Append(ReadUnicode(8));
                            break;
                        default: throw Err($"未知转义 \\{e}");
                    }
                    continue;
                }
                sb.Append(c);
                Advance();
            }
            throw Err("字符串未闭合");
        }

        private string ReadUnicode(int len)
        {
            if (_i + len > _s.Length) throw Err("Unicode 转义不完整");
            var hex = _s.Substring(_i, len);
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp)) throw Err("Unicode 转义无效");
            _i += len;
            return char.ConvertFromUtf32(cp);
        }

        private string ParseLiteralString()
        {
            _i++;
            var sb = new StringBuilder();
            while (!Eof)
            {
                if (Cur == '\'') { _i++; return sb.ToString(); }
                if (Cur == '\n' || Cur == '\r') throw Err("字符串未闭合");
                sb.Append(Cur); _i++;
            }
            throw Err("字符串未闭合");
        }

        private string ParseMultilineBasic()
        {
            _i += 3;
            if (!Eof && Cur == '\r') _i++;
            if (!Eof && Cur == '\n') Advance();
            var sb = new StringBuilder();
            while (!Eof)
            {
                if (Cur == '"' && Peek() == '"' && Peek(2) == '"') { _i += 3; return sb.ToString(); }
                if (Cur == '\\')
                {
                    _i++;
                    if (!Eof && (Cur == '\n' || Cur == '\r' || Cur == ' ' || Cur == '\t'))
                    {
                        while (!Eof && (Cur is ' ' or '\t' or '\r' or '\n')) Advance();
                        continue;
                    }
                    if (Eof) throw Err("转义不完整");
                    var e = Cur;
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); _i++; break;
                        case 't': sb.Append('\t'); _i++; break;
                        case 'r': sb.Append('\r'); _i++; break;
                        case '"': sb.Append('"'); _i++; break;
                        case '\\': sb.Append('\\'); _i++; break;
                        case 'u': _i++; sb.Append(ReadUnicode(4)); break;
                        case 'U': _i++; sb.Append(ReadUnicode(8)); break;
                        default: sb.Append('\\').Append(e); _i++; break;
                    }
                    continue;
                }
                sb.Append(Cur); Advance();
            }
            throw Err("多行字符串未闭合");
        }

        private string ParseMultilineLiteral()
        {
            _i += 3;
            if (!Eof && Cur == '\r') _i++;
            if (!Eof && Cur == '\n') Advance();
            var sb = new StringBuilder();
            while (!Eof)
            {
                if (Cur == '\'' && Peek() == '\'' && Peek(2) == '\'') { _i += 3; return sb.ToString(); }
                sb.Append(Cur); Advance();
            }
            throw Err("多行字符串未闭合");
        }

        private List<object?> ParseArray()
        {
            _i++; // [
            var list = new List<object?>();
            while (true)
            {
                SkipWsCommentsNewlines();
                if (Eof) throw Err("数组未闭合");
                if (Cur == ']') { _i++; return list; }
                list.Add(ParseValue());
                SkipWsCommentsNewlines();
                if (!Eof && Cur == ',') { _i++; continue; }
                if (!Eof && Cur == ']') { _i++; return list; }
                throw Err("数组缺少逗号或 ']'");
            }
        }

        private Dictionary<string, object?> ParseInlineTable()
        {
            _i++; // {
            var d = new Dictionary<string, object?>();
            while (true)
            {
                SkipInlineWs();
                if (Eof) throw Err("内联表未闭合");
                if (Cur == '}') { _i++; return d; }
                ParseKeyValue(d, atRootStatement: false);
                SkipInlineWs();
                if (!Eof && Cur == ',') { _i++; continue; }
                if (!Eof && Cur == '}') { _i++; return d; }
                throw Err("内联表缺少逗号或 '}'");
            }
        }

        private object? ParseBareValue()
        {
            var sb = new StringBuilder();
            while (!Eof && Cur is not (' ' or '\t' or '\r' or '\n' or ',' or ']' or '}' or '#'))
            {
                sb.Append(Cur); _i++;
            }
            var raw = sb.ToString();
            if (raw.Length == 0) throw Err("缺少值");
            if (raw == "true") return true;
            if (raw == "false") return false;
            var cleaned = raw.Replace("_", "");
            if (cleaned.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(cleaned[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hx)) return hx;
            if (cleaned.StartsWith("0o", StringComparison.OrdinalIgnoreCase) && TryParseBase(cleaned[2..], 8, out var oc)) return oc;
            if (cleaned.StartsWith("0b", StringComparison.OrdinalIgnoreCase) && TryParseBase(cleaned[2..], 2, out var bn)) return bn;
            if (long.TryParse(cleaned, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var lv)) return lv;
            if (double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var dv)) return dv;
            // 日期时间等按原始字符串保留，避免破坏未知字段
            return raw;
        }

        private static bool TryParseBase(string s, int b, out long value)
        {
            value = 0;
            foreach (var c in s)
            {
                int d = c - '0';
                if (d < 0 || d >= b) return false;
                value = value * b + d;
            }
            return true;
        }
    }

    // ------------------------------ Writer ------------------------------

    public static string Dump(Dictionary<string, object?> nested)
    {
        var sb = new StringBuilder();
        WriteTable(sb, nested, new List<string>(), isRoot: true);
        return sb.ToString();
    }

    private static void WriteTable(StringBuilder sb, Dictionary<string, object?> table, List<string> path, bool isRoot)
    {
        bool headerWritten = isRoot;
        foreach (var kv in table)
        {
            if (kv.Value is Dictionary<string, object?>) continue;
            if (!headerWritten)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append('[').Append(string.Join(".", path)).Append("]\n");
                headerWritten = true;
            }
            sb.Append(FormatKey(kv.Key)).Append(" = ").Append(FormatValue(kv.Value)).Append('\n');
        }
        foreach (var kv in table)
        {
            if (kv.Value is not Dictionary<string, object?> sub) continue;
            var childPath = new List<string>(path) { kv.Key };
            WriteTable(sb, sub, childPath, isRoot: false);
        }
    }

    private static string FormatKey(string k)
    {
        if (k.Length > 0 && k.All(c => char.IsLetterOrDigit(c) || c is '_' or '-')) return k;
        return FormatString(k);
    }

    public static string FormatValue(object? value)
    {
        switch (value)
        {
            case null: return "\"\"";
            case bool b: return b ? "true" : "false";
            case long l: return l.ToString(CultureInfo.InvariantCulture);
            case int i: return i.ToString(CultureInfo.InvariantCulture);
            case double d:
                var ds = d.ToString("R", CultureInfo.InvariantCulture);
                if (!ds.Contains('.') && !ds.Contains('e') && !ds.Contains('E') && !ds.Contains("inf", StringComparison.OrdinalIgnoreCase) && !ds.Contains("nan", StringComparison.OrdinalIgnoreCase)) ds += ".0";
                return ds;
            case string s: return FormatString(s);
            case List<object?> arr:
                return "[" + string.Join(", ", arr.Select(FormatValue)) + "]";
            case Dictionary<string, object?> tbl:
                return "{ " + string.Join(", ", tbl.Select(kv => FormatKey(kv.Key) + " = " + FormatValue(kv.Value))) + " }";
            default: return FormatString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
        }
    }

    public static string FormatString(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\t': sb.Append("\\t"); break;
                case '\n': sb.Append("\\n"); break;
                case '\f': sb.Append("\\f"); break;
                case '\r': sb.Append("\\r"); break;
                default:
                    if (c < 0x20 || c == 0x7f) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
