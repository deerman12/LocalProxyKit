using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Transform UTF-8 text in memory. Never log the input or include its values in an error.
internal static class Settings
{
    const string Bypass = "localhost;*.localhost;127.0.0.1;[::1];<local>;*.local;10.0.0.0/8;172.16.0.0/12;192.168.0.0/16";
    static readonly string[] Required = { "HTTP_PROXY", "HTTPS_PROXY", "NO_PROXY" };
    static readonly string[] Local = { "localhost", "127.0.0.1", "::1" };
    static readonly Regex Key = new Regex(@"^([ \t]*(?:export[ \t]+)?(https?_proxy|no_proxy|all_proxy|wss?_proxy)[ \t]*=[ \t]*)(.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Value = new Regex(@"^(?:""([^""]*)""|'([^']*)'|([^#'"" \t]*))([ \t]*(?:#.*)?)$");
    static readonly Regex Quoted = new Regex(@"^\s*(?:export\s+)?[a-zA-Z_][\w.-]*\s*=\s*(['""])(.*)$");

    internal static string Endpoint(int port)
    {
        if (port < 1 || port > 65535)
            throw new InvalidOperationException(Lang.Pick("请输入 1 到 65535 之间的端口。", "Enter a port from 1 to 65535."));
        return "http://127.0.0.1:" + port;
    }

    // Locate just the root proxy member. Chromium may reorder properties between apply and undo.
    // A text span avoids reserializing large numbers, escaping or unrelated settings.
    sealed class Profile
    {
        readonly string text;
        int pos;
        int start = -1, end, close;
        bool empty;
        Dictionary<string,string> proxy;
        static readonly Regex Literal = new Regex(@"\G(?:null|true|false|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)");

        public Profile(string raw)
        {
            text = raw ?? "";
            if (text.Length > 0 && text[0] == '\uFEFF') ++pos;
            ReadObject(0, false);
            Space();
            Require(pos == text.Length);
        }
        static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException(Lang.Pick(
                "无法安全识别 Preferences 的 JSON 格式，请先检查原文件。",
                "The Preferences JSON is invalid or ambiguous. Check the original file."));
        }
        void Space()
        {
            while (pos < text.Length && " \t\r\n".IndexOf(text[pos]) >= 0) ++pos;
        }
        bool Eat(char c)
        {
            Space();
            if (pos >= text.Length || text[pos] != c) return false;
            ++pos;
            return true;
        }
        string ReadString(bool capture)
        {
            Require(Eat('"'));
            var value = capture ? new StringBuilder() : null;
            while (pos < text.Length) {
                char c = text[pos++];
                if (c == '"') return capture ? value.ToString() : null;
                Require(c >= ' ');
                if (c == '\\') {
                    Require(pos < text.Length);
                    c = text[pos++];
                    if (c == 'u') {
                        Require(pos + 4 <= text.Length);
                        int code = 0;
                        for (int j = 0; j < 4; ++j) {
                            int digit = "0123456789abcdef".IndexOf(Char.ToLowerInvariant(text[pos++]));
                            Require(digit >= 0);
                            code = code * 16 + digit;
                        }
                        c = (char)code;
                    } else {
                        int index = "\"\\/bfnrt".IndexOf(c);
                        Require(index >= 0);
                        c = "\"\\/\b\f\n\r\t"[index];
                    }
                }
                if (capture) value.Append(c);
            }
            Require(false);
            return null;
        }
        string ReadValue(int depth, bool capture)
        {
            Space();
            Require(depth <= 128 && pos < text.Length);
            switch (text[pos]) {
                case '"': return ReadString(capture);
                case '{': ReadObject(depth, false); break;
                case '[':
                    ++pos;
                    if (!Eat(']')) {
                        do { ReadValue(depth + 1, false); } while (Eat(','));
                        Require(Eat(']'));
                    }
                    break;
                default:
                    Match literal = Literal.Match(text, pos);
                    Require(literal.Success);
                    pos += literal.Length;
                    break;
            }
            return null;
        }
        void ReadObject(int depth, bool isProxy)
        {
            Require(Eat('{'));
            if (Eat('}')) {
                if (depth == 0) { empty = true; close = pos - 1; }
                return;
            }
            int comma = -1;
            var keys = depth == 0 || isProxy ? new HashSet<string>(StringComparer.Ordinal) : null;
            do {
                Space();
                int begin = pos;
                string name = ReadString(keys != null);
                Require((keys == null || keys.Add(name)) && Eat(':'));
                bool target = depth == 0 && name.Equals("proxy", StringComparison.OrdinalIgnoreCase);
                if (target) {
                    Require(name == "proxy" && start < 0);
                    start = comma < 0 ? begin : comma;
                    proxy = new Dictionary<string,string>();
                    ReadObject(1, true);
                    end = pos;
                } else {
                    string value = ReadValue(depth + 1, isProxy);
                    if (isProxy) proxy.Add(name, value);
                }
                if (!Eat(',')) break;
                if (target && comma < 0) end = pos;
                comma = pos - 1;
            } while (true);
            Require(Eat('}'));
            if (depth == 0) close = pos - 1;
        }
        public bool HasProxy { get { return start >= 0; } }
        public bool Matches(string endpoint)
        {
            return HasProxy && proxy.ContainsKey("mode") && proxy["mode"] == "fixed_servers"
                && proxy.ContainsKey("server") && proxy["server"] == endpoint
                && proxy.Count == 3 && proxy.ContainsKey("bypass_list") && proxy["bypass_list"] == Bypass;
        }
        public string WithProxy(string endpoint)
        {
            return text.Insert(close, (empty ? "" : ",") +
                "\"proxy\":{\"mode\":\"fixed_servers\",\"server\":\"" + endpoint + "\",\"bypass_list\":\"" + Bypass + "\"}");
        }
        public string WithoutProxy() { return text.Remove(start, end - start); }
    }

    internal static string Preferences(string raw, int port)
    {
        string endpoint = Endpoint(port);
        var profile = new Profile(raw);
        if (profile.Matches(endpoint)) return raw;
        if (profile.HasProxy) throw new InvalidOperationException(Lang.Pick(
            "客户端的代理或绕过规则与预期不一致。请先撤销本工具的旧配置，或检查原设置。",
            "The client proxy or bypass rules differ. Undo the previous setup or check your existing settings."));
        string result = profile.WithProxy(endpoint);
        if (!new Profile(result).Matches(endpoint)) throw new InvalidOperationException(Lang.Pick(
            "客户端代理配置校验失败。", "Client proxy verification failed."));
        return result;
    }
    internal static string UndoPreferences(string raw, string old, int port)
    {
        var profile = new Profile(raw);
        if (new Profile(old).HasProxy || (profile.HasProxy && !profile.Matches(Endpoint(port))))
            throw new InvalidOperationException(Lang.Pick("客户端代理已另行修改，已停止撤销。",
                "The client proxy has changed. Undo stopped to preserve your settings."));
        if (!profile.HasProxy) return raw;
        string result = profile.WithoutProxy();
        if (new Profile(result).HasProxy) throw new InvalidOperationException(Lang.Pick(
            "未能安全撤销代理设置。", "Unable to safely remove the proxy setting."));
        return result;
    }

    static string[] Lines(string text) { return Regex.Split(text.TrimStart('\uFEFF'), @"(?<=\n)"); }
    static string Body(string line) { return line.TrimEnd('\r','\n'); }
    static string KeyOf(string line) { return Key.Match(Body(line)).Groups[2].Value.ToUpperInvariant(); }
    static string Bom(string raw) { return raw.Length > 0 && raw[0] == '\uFEFF' ? "\uFEFF" : ""; }
    static void VerifyLine(string body)
    {
        var quoted = Quoted.Match(body);
        if (quoted.Success) {
            char q = quoted.Groups[1].Value[0];
            string rest = quoted.Groups[2].Value;
            for (int j = 0; j < rest.Length; j++) {
                if (rest[j] == '\\' && q == '"') { ++j; continue; }
                if (rest[j] == q) return;
            }
        } else if (!body.EndsWith("\\",StringComparison.Ordinal) || body.TrimStart().StartsWith("#")) return;
        throw new InvalidOperationException(Lang.Pick(".env 中有跨行变量或未闭合的引号，已保留原文件。",
            "A multiline or unclosed value in .env prevents safe editing."));
    }
    internal static string Env(string raw, int port, out bool replaces)
    {
        replaces = false;
        string endpoint = Endpoint(port);
        if (raw.StartsWith("\uFEFF\uFEFF", StringComparison.Ordinal) || Regex.IsMatch(raw,@"\r(?!\n)"))
            throw new InvalidOperationException(Lang.Pick("无法识别 .env 的文本格式。", "Unsupported .env text format."));
        string[] lines = Lines(raw);
        var seen = new HashSet<string>();
        string nl = raw.Contains("\n") && !raw.Contains("\r\n") ? "\n" : "\r\n";
        for (int i=0; i<lines.Length; ++i) {
            string body = Body(lines[i]);
            VerifyLine(body);
            var m = Key.Match(body);
            if (!m.Success) continue;
            string name = KeyOf(lines[i]);
            var v = Value.Match(m.Groups[3].Value);
            if (!v.Success) throw new InvalidOperationException(Lang.Pick(
                ".env 中的 " + name + " 写法无法安全识别，请先检查。",
                "Check the format of " + name + " in .env before continuing."));
            string value = v.Groups[1].Value + v.Groups[2].Value + v.Groups[3].Value;
            seen.Add(name);
            string desired = endpoint;
            if (name == "NO_PROXY") {
                var existing = value.Split(',').Select(s => s.Trim()).ToArray();
                if (existing.Contains("*") || value.IndexOfAny(new[]{'$', '"', '\\'}) >= 0)
                    throw new InvalidOperationException(Lang.Pick("请先确认现有自定义 NO_PROXY 规则。",
                        "Check your custom NO_PROXY rules before continuing."));
                string[] missing = Local.Except(existing, StringComparer.OrdinalIgnoreCase).ToArray();
                if (missing.Length == 0) continue;
                desired = (String.IsNullOrWhiteSpace(value) ? "" : value.TrimEnd(',') + ",") + String.Join(",",missing);
            } else {
                if (value == endpoint || value == endpoint + "/") continue;
                if (value.Length > 0 && !Regex.IsMatch(value, @"^http://(127\.0\.0\.1|localhost):[0-9]+/?$",RegexOptions.IgnoreCase))
                    throw new InvalidOperationException(Lang.Pick(
                        ".env 已有非本机 HTTP 代理或自定义变量。为保留原设置，已停止。",
                        "A different proxy or custom value in .env was preserved. No changes made."));
                if (value.Length > 0) replaces = true;
            }
            lines[i] = m.Groups[1].Value + "\"" + desired + "\"" + v.Groups[4].Value + lines[i].Substring(body.Length);
        }
        var text = new StringBuilder(String.Concat(lines));
        foreach (string name in Required) {
            if (seen.Contains(name)) continue;
            if (text.Length > 0 && text[text.Length-1] != '\n') text.Append(nl);
            text.Append(name).Append("=\"").Append(name == "NO_PROXY" ? String.Join(",",Local) : endpoint).Append("\"").Append(nl);
        }
        return Bom(raw) + text;
    }
    internal static string UndoEnv(string raw, string old, int port)
    {
        bool ignored;
        string installed = Env(old,port,out ignored);
        if (raw == installed || raw == old) return old;
        Env(raw,port,out ignored);
        var current = Lines(raw).ToList();
        var baseline = Lines(old);
        var applied = Lines(installed);
        foreach (string key in applied.Select(KeyOf).Where(k => k.Length > 0).Distinct()) {
            var original = baseline.Where(x=>KeyOf(x)==key).Select(Body).ToArray();
            var expected = applied.Where(x=>KeyOf(x)==key).Select(Body).ToArray();
            var found = current.Where(x=>KeyOf(x)==key).Select(Body).ToArray();
            if (original.SequenceEqual(expected) || found.SequenceEqual(original)) continue;
            if (!expected.SequenceEqual(found)) throw new InvalidOperationException(Lang.Pick(
                key + " 已被修改，自动撤销已停止。",
                key + " has changed. Undo stopped to preserve your settings."));
            if (original.Length == 0) current.RemoveAll(x=>KeyOf(x)==key);
            else {
                int index = 0;
                for(int i=0; i<current.Count; ++i)
                    if(KeyOf(current[i])==key) current[i] = original[index++] + current[i].Substring(Body(current[i]).Length);
            }
        }
        return Bom(raw) + String.Concat(current);
    }
}
