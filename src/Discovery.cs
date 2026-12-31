using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class Candidate
{
    internal string Product;
    internal int Port;
    internal int Pid;
    internal bool Confirmed; // A settings value matches a live listener. This says nothing about connectivity.
    internal string Source;
}

// Read-only. Neither a process name nor a configured port authenticates a proxy.
internal static class Discovery
{
    const string VergeDir = "io.github.clash-verge-rev.clash-verge-rev";
    const string FlDir = @"com.follow\clash";
    const string V2File = @"guiConfigs\guiNConfig.json";
    const int JsonLimit = 1024 * 1024;

    internal static int Owner(int port)
    {
        int id;
        return port > 0 && port <= 65535 && Listeners().TryGetValue(port, out id) ? id : 0;
    }

    internal static bool Listening(int port) { return Owner(port) > 0; }

    internal static List<Candidate> Find()
    {
        var table = Listeners();
        var processes = Processes();
        var results = new List<Candidate>();
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var group in table.Where(p => p.Value > 0).GroupBy(p => p.Value)) {
            ProcessEntry engine;
            if (!processes.TryGetValue(group.Key, out engine)) continue;
            var parent = Ancestor(engine, processes);
            string product = Classify(engine.FileName, parent.FileName);
            if (product == null) continue;
            string folder = product == "v2rayN" ? ProgramDirectory(parent.Pid) : null;
            var candidate = Match(product, group.Select(p => p.Key), roaming, local, folder, Read);
            if (candidate != null) {
                candidate.Pid = group.Key;
                results.Add(candidate);
            }
        }
        return results.OrderByDescending(c => c.Confirmed).ThenBy(c => c.Port).ToList();
    }

    // Only app-specific executables and engines with matching parentage qualify.
    // In particular, a bare xray or sing-box process may belong to a different app.
    internal static string Classify(string engine, string parent)
    {
        switch ((engine ?? "").ToLowerInvariant()) {
            case "verge-mihomo.exe":
            case "verge-mihomo-alpha.exe":
                return "Clash Verge";
            case "flclashcore.exe":
                return "FlClash";
            case "xray.exe":
            case "v2ray.exe":
            case "sing-box.exe":
            case "sing-box-client.exe":
            case "clash.exe":
            case "mihomo-windows-amd64-v1.exe":
            case "mihomo-windows-amd64-compatible.exe":
            case "mihomo-windows-amd64.exe":
            case "mihomo-windows-arm64.exe":
            case "mihomo.exe":
            case "mihomo-alpha.exe":
                if (String.Equals(parent, "v2rayN.exe", StringComparison.OrdinalIgnoreCase)) return "v2rayN";
                if (!engine.StartsWith("mihomo", StringComparison.OrdinalIgnoreCase)) break;
                if (String.Equals(parent, "clash-verge.exe", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(parent, "clash-verge-service.exe", StringComparison.OrdinalIgnoreCase))
                    return "Clash Verge";
                if (String.Equals(parent, "FlClash.exe", StringComparison.OrdinalIgnoreCase)) return "FlClash";
                break;
        }
        return null;
    }

    static ProcessEntry Ancestor(ProcessEntry p, Dictionary<int, ProcessEntry> processes)
    {
        for (int depth = 0; depth < 4; depth++) {
            if (!processes.TryGetValue(p.Parent, out p)) break;
            switch (p.FileName.ToLowerInvariant()) {
                case "v2rayn.exe":
                case "clash-verge.exe":
                case "clash-verge-service.exe":
                case "flclash.exe":
                    return p;
            }
        }
        return new ProcessEntry();
    }

    static string ProgramDirectory(int id)
    {
        try {
            using (var p = Process.GetProcessById(id)) {
                string exe = p.MainModule.FileName;
                if (String.Equals(Path.GetFileName(exe), "v2rayN.exe", StringComparison.OrdinalIgnoreCase))
                    return Path.GetDirectoryName(exe);
            }
        } catch (Win32Exception) { }
          catch (ArgumentException) { }
          catch (InvalidOperationException) { }
          catch (IOException) { }
        return null;
    }

    internal static Candidate Match(string product, IEnumerable<int> ports, string roaming,
                                    string local, string program, Func<string, string> read)
    {
        var live = new HashSet<int>(ports);
        int port = 0;
        int[] defaults;
        string source;
        switch (product) {
            case "Clash Verge":
                source = "clash-verge.yaml";
                port = YamlPort(From(roaming, VergeDir, source, read), "mixed-port");
                if (port == 0) {
                    source = "verge.yaml";
                    port = YamlPort(From(roaming, VergeDir, source, read), "verge_mixed_port");
                }
                if (port == 0) {
                    source = "config.yaml";
                    port = YamlPort(From(roaming, VergeDir, source, read), "mixed-port");
                }
                defaults = new[] { 7897, 7890 };
                break;
            case "FlClash":
                source = "shared_preferences.json";
                port = FlPort(From(roaming, FlDir, source, read));
                if (port == 0) port = FlPort(From(local, FlDir, source, read));
                defaults = new[] { 7890 };
                break;
            case "v2rayN":
                source = "guiNConfig.json";
                port = V2Port(From(program, "", V2File, read));
                if (port == 0) port = V2Port(From(local, "v2rayN", V2File, read));
                defaults = new[] { 10808 };
                break;
            default:
                return null;
        }
        // Never fall back to another listener when settings specify a different port.
        if (port > 0 && live.Contains(port))
            return new Candidate { Product = product, Port = port, Confirmed = true, Source = source };
        if (port != 0) return null;
        var common = defaults.Where(live.Contains).ToArray();
        if (common.Length != 1) return null;
        return new Candidate { Product = product, Port = common[0], Confirmed = false, Source = "TCP" };
    }

    static string From(string root, string dir, string leaf, Func<string, string> read)
    {
        if (String.IsNullOrWhiteSpace(root)) return null;
        try { return read(Path.Combine(root, dir, leaf)); }
        catch (ArgumentException) { return null; }
        catch (IOException) { return null; }
    }

    // Fixed paths only. Avoid shares, junctions, links and unbounded reads as files change.
    static string Read(string path)
    {
        try {
            if (path.Length < 3 || path[1] != ':' || path[2] != '\\') return null;
            var drive = new DriveInfo(path.Substring(0, 3));
            if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) return null;
            for (int i = 3; i < path.Length; i++) {
                if (path[i] != '\\') continue;
                if ((File.GetAttributes(path.Substring(0, i)) & FileAttributes.ReparsePoint) != 0) return null;
            }
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                return null;
            bool yaml = path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase);
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                if (yaml) return PortHeader(f);
                long size = f.Length;
                if (size > JsonLimit) return null;
                int count = (int)size;
                var data = new byte[count];
                int n = 0;
                while (n < count) {
                    int next = f.Read(data, n, count - n);
                    if (next == 0) return null;
                    n += next;
                }
                if (f.Length != count) return null;
                return Encoding.UTF8.GetString(data, 0, count).TrimStart('\uFEFF');
            }
        } catch (IOException) { }
          catch (UnauthorizedAccessException) { }
          catch (System.Security.SecurityException) { }
          catch (NotSupportedException) { }
        return null;
    }

    // Runtime YAML can also contain profiles. Keep only the port fields in the header.
    internal static string PortHeader(Stream input)
    {
        var values = new StringBuilder();
        var line = new byte[2048];
        int length = 0;
        for (int i = 0; i < 16384; i++) {
            int b = input.ReadByte();
            if (b != -1 && b != '\n') {
                if (length == line.Length) break;
                line[length++] = (byte)b;
                continue;
            }
            string s = Encoding.UTF8.GetString(line, 0, length).TrimStart('\uFEFF');
            if (s.StartsWith("proxies:", StringComparison.Ordinal) ||
                s.StartsWith("proxy-providers:", StringComparison.Ordinal) ||
                s.StartsWith("proxy-groups:", StringComparison.Ordinal) ||
                s.StartsWith("rules:", StringComparison.Ordinal)) break;
            if (s.StartsWith("mixed-port:", StringComparison.Ordinal) ||
                s.StartsWith("verge_mixed_port:", StringComparison.Ordinal)) values.AppendLine(s);
            if (b == -1) break;
            length = 0;
        }
        return values.ToString();
    }

    static int Port(object value)
    {
        int n;
        return Int32.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
            NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0 && n <= 65535 ? n : -1;
    }

    // Zero denotes missing settings. Negative values indicate ambiguous, malformed or disabled ports.
    static int YamlPort(string text, string key)
    {
        if (text == null) return 0;
        string prefix = key + ":";
        int port = 0;
        using (var reader = new StringReader(text)) {
            string line;
            while ((line = reader.ReadLine()) != null) {
                if (!line.StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (port != 0) return -1;
                string s = line.Substring(prefix.Length).Split('#')[0].Trim().Trim('\'', '"');
                if (s != "null" && s != "~") port = Port(s);
            }
        }
        return port;
    }

    static object Json(string text)
    {
        if (String.IsNullOrWhiteSpace(text)) return null;
        try {
            return new JavaScriptSerializer { MaxJsonLength = JsonLimit, RecursionLimit = 48 }
                .DeserializeObject(text);
        } catch (ArgumentException) { }
          catch (InvalidOperationException) { }
          catch (FormatException) { }
          catch (OverflowException) { }
        return null;
    }

    static object Field(object obj, string key)
    {
        var map = obj as Dictionary<string, object>;
        if (map != null)
            foreach (var item in map)
                if (String.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)) return item.Value;
        return null;
    }

    static int V2Port(string text)
    {
        var list = Field(Json(text), "Inbound") as object[];
        if (list == null || list.Length == 0) return 0;
        object port = Field(list[0], "LocalPort");
        return port == null ? 0 : Port(port);
    }

    static int FlPort(string text)
    {
        object prefs = Json(text);
        var config = Field(prefs, "flutter.config") ?? Field(prefs, "config");
        var patch = config == null
            ? Field(prefs, "flutter.clash_config") ?? Field(prefs, "clash_config")
            : Field(config is string ? Json((string)config) : config, "patchClashConfig");
        if (patch is string) patch = Json((string)patch);
        object port = Field(patch, "mixed-port");
        return port == null ? 0 : Port(port);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcessEntry
    {
        internal int Size, Usage, Pid;
        internal UIntPtr HeapId;
        internal int Module, Threads, Parent, Priority, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        internal string FileName;
    }

    [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", ExactSpelling = true)] static extern bool Process32FirstW(IntPtr h, ref ProcessEntry e);
    [DllImport("kernel32.dll", ExactSpelling = true)] static extern bool Process32NextW(IntPtr h, ref ProcessEntry e);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static Dictionary<int, ProcessEntry> Processes()
    {
        var processes = new Dictionary<int, ProcessEntry>();
        IntPtr h = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
        if (h == new IntPtr(-1)) return processes;
        try {
            var p = new ProcessEntry { Size = Marshal.SizeOf(typeof(ProcessEntry)) };
            if (Process32FirstW(h, ref p)) {
                do { processes[p.Pid] = p; } while (Process32NextW(h, ref p));
            }
        } finally { CloseHandle(h); }
        return processes;
    }

    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr buffer, ref int size, bool sort, int family, int kind, uint reserved);

    // MIB_TCPTABLE_OWNER_PID for AF_INET. The local port occupies two network-order bytes.
    static Dictionary<int, int> Listeners()
    {
        var result = new Dictionary<int, int>();
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 3, 0);
        for (int attempt = 0; attempt < 3 && size >= 4 && size <= 16 * 1024 * 1024; attempt++) {
            int capacity = size;
            var buffer = Marshal.AllocHGlobal(capacity);
            try {
                uint rc = GetExtendedTcpTable(buffer, ref size, false, 2, 3, 0);
                if (rc == 122) continue; // ERROR_INSUFFICIENT_BUFFER if another listener appeared
                if (rc != 0) break;
                int count = Marshal.ReadInt32(buffer);
                if (count < 0 || count > (capacity - 4) / 24) break;
                for (int i = 0; i < count; i++) {
                    int row = 4 + 24 * i;
                    int port = 256 * Marshal.ReadByte(buffer, row + 8) + Marshal.ReadByte(buffer, row + 9);
                    AddOwner(result, Marshal.ReadInt32(buffer, row + 4), port, Marshal.ReadInt32(buffer, row + 20));
                }
                break;
            } finally { Marshal.FreeHGlobal(buffer); }
        }
        return result;
    }

    internal static void AddOwner(Dictionary<int, int> result, int address, int port, int pid)
    {
        if (address != 0 && address != 0x0100007F) return; // 0.0.0.0 or 127.0.0.1 on Windows
        int existing;
        if (pid <= 0 || (result.TryGetValue(port, out existing) && existing != pid)) pid = 0;
        result[port] = pid;
    }
}
