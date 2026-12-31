using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("LocalProxyKit")]
[assembly: AssemblyProduct("LocalProxyKit")]
[assembly: AssemblyDescription("Independent local proxy configuration for Codex on Windows")]
[assembly: AssemblyCopyright("Copyright (c) 2026 LocalProxyKit contributors")]
[assembly: AssemblyVersion("3.2.0.0")]
[assembly: AssemblyFileVersion("3.2.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

internal sealed class Services
{
    internal Func<List<Candidate>> Scan = Discovery.Find;
    internal Func<int,int> Owner = Discovery.Owner;
    internal Func<bool> ClientOpen = WindowsState.ClientOpen;
    internal Func<bool> SystemProxy = WindowsState.SystemProxy;
    internal Func<int,int,TestResult> Test = (port,pid) => ProxyTest.Run(port,pid);
    internal Func<Window,string,bool> Confirm = (window,question) =>
        MessageBox.Show(window, question, "LocalProxyKit", MessageBoxButton.YesNo,
                         MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
}

internal static class Program
{
    [STAThread]
    public static int Main()
    {
        try {
            bool first;
            using (var instance = new Mutex(false, @"Local\LocalProxyKit-Desktop-Setup", out first)) {
                if (!first) {
                    MessageBox.Show(Lang.Pick("配置工具已打开。请切换到已有窗口。","The setup tool is already open."), "LocalProxyKit");
                    return 0;
                }
                var app = new Application();
                var view = new Panel(Configuration.Current(), new Services());
                return app.Run(view.Window);
            }
        } catch (Exception ex) {
            MessageBox.Show(Lang.Failure(ex), "LocalProxyKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 1;
        }
    }
}
