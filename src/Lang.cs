using System;
using System.Globalization;
using System.IO;

internal static class Lang
{
    internal static bool English = !CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    internal static string Pick(string zh, string en) { return English ? en : zh; }

    internal static string Failure(Exception ex)
    {
        if (ex is InvalidOperationException && ex.TargetSite != null &&
            ex.TargetSite.Module.Assembly == typeof(Lang).Assembly) return ex.Message;
        if (ex is UnauthorizedAccessException)
            return Pick("没有访问权限。请使用自己的 Windows 账户或联系 IT。",
                        "Access denied. Use your own Windows account or contact IT.");
        if (ex is IOException)
            return Pick("无法读写配置。请退出应用并检查磁盘空间和访问权限。",
                        "Cannot access the files. Exit the app and check disk space and permissions.");
        if (ex is System.Text.DecoderFallbackException)
            return Pick("请检查配置文件是否为 UTF-8 编码。","Check that both files use UTF-8.");
        return Pick("请检查应用版本、文件和当前用户权限。","Check the app version, files and account permissions.");
    }

    internal static string TestError(TestStatus state)
    {
        switch (state) {
            case TestStatus.NotHttp:
                return Pick("未收到 HTTP 代理响应。请使用 HTTP 或混合端口，不能使用纯 SOCKS 或控制端口。",
                    "No HTTP proxy response. Select an HTTP or mixed port, not a SOCKS-only or control port.");
            case TestStatus.Authentication:
                return Pick("此代理需要认证。当前版本只支持无认证的本机 HTTP 代理。",
                    "Proxy credentials are required. Use a local proxy that needs no authentication.");
            case TestStatus.Rejected:
                return Pick("代理拒绝建立隧道。请检查端口、节点和 chatgpt.com 分流规则。",
                    "The proxy rejected CONNECT. Check the port, upstream and rules for chatgpt.com.");
            case TestStatus.Tls:
                return Pick("TLS 连接未通过验证。请检查网络、系统时间及代理节点，勿关闭证书验证。",
                    "TLS verification failed. Check the network, system time and upstream. Keep certificate validation enabled.");
            case TestStatus.Timeout:
                return Pick("连接超时。请检查节点，确认端口支持 HTTP CONNECT 后重试。",
                    "Connection timed out. Check your upstream and use a port that accepts HTTP CONNECT.");
            case TestStatus.Changed:
                return Pick("监听进程发生变化，请重新检测。","The listener changed. Refresh and try again.");
            default:
                return Pick("无法连接到这个本机端口，请检查代理软件。","Cannot connect to this local port. Check your proxy app.");
        }
    }
}
