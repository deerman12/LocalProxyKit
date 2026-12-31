using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal static class DiscoveryTests
{
    static int checks;
    static void Check(bool passed, string label)
    {
        if (!passed) throw new Exception("Discovery: " + label);
        checks++;
    }

    const string Roaming = @"C:\用户\测试\Roaming";
    const string Local = @"C:\用户\测试\Local";
    const string Program = @"D:\工具\v2rayN";
    const string Verge = Roaming + @"\io.github.clash-verge-rev.clash-verge-rev\";
    const string FlFile = @"\com.follow\clash\shared_preferences.json";
    const string V2File = @"\guiConfigs\guiNConfig.json";

    static Candidate Match(string product, string file, string text, params int[] ports)
    {
        return Discovery.Match(product, ports, Roaming, Local, Program, path => {
            Check(path == Verge + "clash-verge.yaml" || path == Verge + "verge.yaml" ||
                path == Verge + "config.yaml" || path == Local + FlFile || path == Roaming + FlFile ||
                path == Program + V2File || path == Local + @"\v2rayN" + V2File, "fixed paths");
            return path == file ? text : null;
        });
    }

    static void Verified(Candidate c, string product, int port, string file)
    {
        Check(c != null && c.Confirmed && c.Product == product && c.Port == port &&
            c.Source == Path.GetFileName(file), "configured port: " + product + " " + port);
    }

    internal static void Run()
    {
        checks = 0;
        var owners = new Dictionary<int, int>();
        Discovery.AddOwner(owners, 0x0200007F, 10808, 99);
        Discovery.AddOwner(owners, 0x0101A8C0, 10808, 99);
        Check(owners.Count == 0, "other local addresses ignored");
        Discovery.AddOwner(owners, 0x0100007F, 10808, 7);
        Discovery.AddOwner(owners, 0, 10808, 7);
        Check(owners[10808] == 7, "loopback and wildcard have same owner");
        Discovery.AddOwner(owners, 0, 10808, 12);
        Discovery.AddOwner(owners, 0x0100007F, 10808, 7);
        Check(owners[10808] == 0, "ambiguous owners stay ambiguous");
        Check(Discovery.Owner(0) == 0 && !Discovery.Listening(65536), "invalid ports");

        Check(Discovery.Classify("verge-mihomo-alpha.exe", null) == "Clash Verge", "Verge alpha");
        Check(Discovery.Classify("mihomo.exe", "Clash-Verge-Service.exe") == "Clash Verge", "Verge service");
        Check(Discovery.Classify("FlClashCore.EXE", null) == "FlClash", "FlClash service");
        foreach (string exe in new[] { "xray.exe", "v2ray.exe", "sing-box.exe", "sing-box-client.exe",
                "mihomo.exe", "mihomo-windows-amd64-v1.exe", "clash.exe" }) {
            Check(Discovery.Classify(exe, "V2RAYN.EXE") == "v2rayN", "v2rayN engine");
            Check(Discovery.Classify(exe, "unrelated.exe") == null, "no unrelated app");
        }
        Check(Discovery.Classify("not-xray.exe", "v2rayN.exe") == null, "no partial name");

        const string verge = "Clash Verge", fl = "FlClash", v2 = "v2rayN";
        var header = Encoding.UTF8.GetBytes("\uFEFFmixed-port: 12345\r\nsecret: example\r\nproxies:\r\n");
        using (var input = new MemoryStream()) {
            input.Write(header, 0, header.Length);
            input.WriteByte((byte)'x');
            input.Position = 0;
            Check(Discovery.PortHeader(input).Trim() == "mixed-port: 12345", "keep port only");
            Check(input.Position == header.Length, "stop before profile data");
        }
        using (var input = new MemoryStream(new byte[65536])) {
            Discovery.PortHeader(input);
            Check(input.Position < 4096, "stop on oversized line");
        }
        string file = Verge + "clash-verge.yaml";
        Verified(Match(verge, file, "  mixed-port: 7890\nmixed-port: '12345' # comment\n", 7890, 9090, 12345),
            verge, 12345, file);
        Verified(Match(verge, Verge + "verge.yaml", "verge_mixed_port: 25678", 25678),
            verge, 25678, "verge.yaml");
        Verified(Match(verge, Verge + "config.yaml", "mixed-port: 7897", 7897), verge, 7897, "config.yaml");
        Check(Match(verge, file, "mixed-port: 3456", 7897) == null, "configured listener missing");
        Check(Match(verge, file, "mixed-port: 7897\nmixed-port: 7890", 7897) == null, "duplicate key");
        Check(Match(verge, file, "mixed-port: 0", 7890) == null, "disabled mixed listener");
        Check(Match(verge, null, null, 7897, 7890) == null, "no arbitrary default");
        Check(Match(verge, null, null, 9090, 9097) == null, "no controller guess");
        var guessed = Match(verge, null, null, 9097, 7897);
        Check(guessed != null && guessed.Port == 7897 && !guessed.Confirmed, "default requires confirmation");

        const string prefs = "{\"flutter.config\":\"{\\\"patchClashConfig\\\":{\\\"mixed-port\\\":23456}}\"}";
        Verified(Match(fl, Roaming + FlFile, prefs, 23456, 9090), fl, 23456, FlFile);
        Verified(Match(fl, Local + FlFile, prefs, 23456), fl, 23456, FlFile);
        Verified(Match(fl, Roaming + FlFile, "{\"flutter.clash_config\":\"{\\\"mixed-port\\\":34567}\"}",
            34567), fl, 34567, FlFile);
        Check(Match(fl, Roaming + FlFile, "{\"flutter.profiles\":{\"mixed-port\":23456}}", 23456) == null,
            "ignore unrelated fields");
        Check(Match(fl, null, null, 9090) == null, "no arbitrary FlClash listener");

        const string inbound = "{\"Inbound\":[{\"LocalPort\":24680},{\"LocalPort\":10808}]}";
        Verified(Match(v2, Program + V2File, inbound, 10808, 24680), v2, 24680, V2File);
        Verified(Match(v2, Local + @"\v2rayN" + V2File, inbound.ToLowerInvariant(), 24680), v2, 24680, V2File);
        Check(Match(v2, Program + V2File, inbound, 24681, 10808) == null, "no port increment");
        Check(Match(v2, Program + V2File, "{\"Inbound\":[{\"LocalPort\":65536}]}", 10808) == null,
            "invalid configured port");
        Check(Match(v2, Program + V2File, "{", 10809) == null, "malformed JSON");
        Check(Match(v2, Program + V2File, "{\"LocalPort\":24680}", 24680) == null, "top-level port ignored");
        Check(Match("Other", null, null, 7890) == null, "manual entry for unknown applications");
        Console.WriteLine("Discovery tests passed: " + checks);
    }
}
