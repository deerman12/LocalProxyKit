using System;
using System.Diagnostics;
using Microsoft.Win32;

internal static class WindowsState
{
    internal static bool ClientOpen()
    {
        using (var current = Process.GetCurrentProcess()) {
            foreach (var name in new[] {"ChatGPT", "codex"}) {
                var processes = Process.GetProcessesByName(name);
                try {
                    foreach (var p in processes) {
                        try { if (p.SessionId == current.SessionId) return true; }
                        catch (InvalidOperationException) { }
                    }
                } finally { foreach (var p in processes) p.Dispose(); }
            }
        }
        return false;
    }

    internal static bool SystemProxy()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings")) {
            return key != null && (Convert.ToInt32(key.GetValue("ProxyEnable", 0)) != 0 ||
                !String.IsNullOrWhiteSpace(key.GetValue("AutoConfigURL") as string));
        }
    }
}
