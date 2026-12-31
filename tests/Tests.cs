using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class Tests
{
    static int checks;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("UI: "+label);
        ++checks;
    }
    static void Wait(Task task)
    {
        var frame = new DispatcherFrame();
        var dispatcher = Dispatcher.CurrentDispatcher;
        task.ContinueWith(t=>dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)));
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }
    static void ClickPrimary(Button button)
    {
        Check(button.IsEnabled, "primary action must be ready");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var frame=new DispatcherFrame();
        var limit=System.Diagnostics.Stopwatch.StartNew();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(10)};
        timer.Tick+=(s,e)=>{ if (button.IsEnabled || limit.ElapsedMilliseconds>5000) frame.Continue=false; };
        timer.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
        Check(button.IsEnabled,"button click completed");
    }
    static void Remeasure(DependencyObject element)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)
            Remeasure(VisualTreeHelper.GetChild(element,i));
        var item=element as UIElement;
        if (item!=null) item.InvalidateMeasure();
    }
    static void Save(Window view, string name, int width=665, int scale=1)
    {
        var el=(FrameworkElement)view.Content;
        // The offscreen visual tree has no HWND to schedule layout for changes
        // to a collapsed panel, a localized label or a responsive control.
        for(int pass=0;pass<3;pass++) {
            Remeasure(el);
            el.Measure(new Size(width,Double.PositiveInfinity));
            el.Arrange(new Rect(0,0,width,el.DesiredSize.Height));
            el.UpdateLayout();
        }
        var image=new RenderTargetBitmap(width*scale,(int)Math.Ceiling(el.ActualHeight)*scale,96*scale,96*scale,PixelFormats.Pbgra32);
        image.Render(el);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"))) encoder.Save(file);
    }
    static void Ui()
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        Lang.English=false;
        var dir=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "ui-"+Guid.NewGuid().ToString("N"))).FullName;
        var cfg=new Configuration(Path.Combine(dir,"Preferences"),Path.Combine(dir,".env"));
        const string original="{\"theme\":\"light\"}";
        File.WriteAllText(cfg.Profile,original);
        int tests=0, confirms=0, pid=145;
        bool open=false, system=false, accepted=true;
        TestStatus status=TestStatus.Valid;
        var samples=new List<Candidate> {
            new Candidate { Product="Clash Verge",Port=7897,Pid=pid,Confirmed=true }
        };
        Action during=()=>{};
        var services=new Services {
            Scan=()=>samples.ToList(), Owner=p=>pid, ClientOpen=()=>open, SystemProxy=()=>system,
            Test=(p,id)=>{ ++tests; during(); return new TestResult(status,p,id,235); },
            Confirm=(w,q)=>{ ++confirms; return accepted; }
        };
        var panel=new Panel(cfg,services);
        var win=panel.Window;
        Func<string,Button> button=s=>(Button)win.FindName(s);
        Action<string> click=s=>button(s).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var choices=(ComboBox)win.FindName("Choices");
        var manual=(RadioButton)win.FindName("Manual");
        var port=(TextBox)win.FindName("Port");
        Func<string,string> label=s=>((TextBlock)win.FindName(s)).Text;
        Func<string,Color> color=s=>((SolidColorBrush)win.FindResource(s)).Color;
        Func<string,Color> dot=s=>((SolidColorBrush)((System.Windows.Shapes.Ellipse)win.FindName(s+"Dot")).Fill).Color;
        Func<bool> clean=()=>File.ReadAllText(cfg.Profile)==original && !File.Exists(cfg.EnvFile) && !cfg.CanUndo;
        Func<string> action=()=>button("Apply").Content.ToString();
        Func<string,bool> shown=s=>((FrameworkElement)win.FindName(s)).Visibility==Visibility.Visible;
        Action<int> menu=i=>((MenuItem)button("Logo").ContextMenu.Items[i]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(choices.SelectedIndex==1 && button("Apply").IsEnabled,"one confirmed selection");
        Check(action()=="一键配置" && win.FindName("Test")==null && !shown("Guide"),"one primary action");
        Check(label("EnvLabel")=="后端代理（.env）","no extra spaces or separators");
        Check(label("Version")=="v"+typeof(Panel).Assembly.GetName().Version.ToString(2),"version matches assembly");
        Check(label("Connection")=="已监听，待测试" && label("Client")=="已退出","initial status copy");
        Check(choices.Text.Contains("Clash Verge") && choices.Text.Contains("127.0.0.1:7897"),"complete endpoint");
        Save(win,"ready-zh",665,2);
        var root=(FrameworkElement)win.Content;
        double cardHeight=((Border)win.FindName("Card")).ActualHeight;
        Check(Math.Abs(root.ActualWidth-665)<1 && Math.Abs(root.ActualHeight-591)<3,
              "compact frame proportions: "+root.ActualWidth+" x "+root.ActualHeight);
        Check(Math.Abs(cardHeight-341)<2 && Math.Abs(button("Apply").ActualHeight-47)<1,
            "card and primary button dimensions: "+cardHeight+" / "+button("Apply").ActualHeight);
        Check(dot("Client")==color("Active") && dot("Connection")==color("Neutral"),"listener is not a passed test");
        Check(dot("Profile")==color("Neutral") && dot("Env")==color("Neutral"),"no matching files");
        var light=color("Page");
        menu(1);
        Check(color("Page")!=light && choices.SelectedIndex==1 && clean() && tests==0,"temporary theme");
        menu(0);
        Check(!shown("Home") && shown("HelpPage"),"open help from menu");
        Save(win,"help-dark");
        click("LanguageButton");
        Check(label("HelpTitle").Contains("Codex") && Lang.English && button("Back").Content.ToString()=="Back to setup","help changes language");
        click("LanguageButton");
        click("Back");
        menu(1);
        Check(color("Page")==light && choices.SelectedIndex==1 && button("Apply").IsEnabled,"return from help");
        File.WriteAllText(cfg.Profile,Settings.Preferences(original,7897));
        panel.Inspect();
        Check(action()=="一键配置" && dot("Profile")==color("Active") && dot("Env")==color("Neutral"),"one matching file");
        Save(win,"partial-zh",665,2);
        Save(win,"narrow-zh",430);
        Check(!shown("RefreshLabel") && button("Refresh").ActualWidth<50,"compact refresh for narrow windows");
        bool replaced;
        File.WriteAllText(cfg.EnvFile,Settings.Env("",7897,out replaced));
        panel.Inspect();
        Check(action()=="测试连接" && !button("Undo").IsEnabled && button("Apply").IsEnabled
            && shown("Guide") && label("Hint").Contains("备份"),"preconfigured without a backup");
        Save(win,"existing-zh");
        File.WriteAllText(cfg.Profile,original);
        panel.Inspect(true);
        Wait(panel.RunPrimary());
        Check(!button("Apply").IsEnabled && tests==0 && !cfg.CanUndo && File.ReadAllText(cfg.Profile)==original,
              "a focus click on Test cannot apply after another process changed settings");
        click("Refresh");
        panel.Inspect();
        Check(action()=="一键配置" && dot("Profile")==color("Neutral") && dot("Env")==color("Active"),"only environment matches");
        File.Delete(cfg.EnvFile);
        panel.Inspect();
        samples.Add(new Candidate { Product="v2rayN", Port=10808, Pid=pid, Confirmed=true });
        click("Refresh");
        Check(choices.SelectedIndex==0 && !button("Apply").IsEnabled,"choose among multiple");
        Check(label("Profile")=="待检测" && label("Connection")=="待检测","no invented status");
        Save(win,"choose-zh");
        choices.SelectedIndex=2;
        click("LanguageButton");
        Check(Lang.English && choices.SelectedIndex==2 && action()=="Apply" && button("Apply").IsEnabled,"keep selected port");
        Save(win,"ready-en",665,2);
        samples.RemoveAt(0);
        samples[0].Confirmed=false;
        click("Refresh");
        Check(choices.SelectedIndex==0 && !button("Apply").IsEnabled,"unconfirmed needs selection");
        choices.SelectedIndex=1;
        Check(shown("PortTip"),"unconfirmed notice");
        pid++;
        panel.Inspect();
        Check(!button("Apply").IsEnabled,"reject stale identity");
        manual.IsChecked=true;
        Save(win,"enter-en");
        Check(shown("PortInput") && !shown("Choices"),"editable port");
        foreach (string s in new[]{"", "0", "65536", "100000", "+10808", "123:4", "1.2.3.4"}) {
            port.Text=s;
            panel.Inspect();
            Check(!button("Apply").IsEnabled,"reject invalid port");
        }
        port.Text="24567";
        click("Refresh");
        Check(port.Text=="24567" && button("Apply").IsEnabled,"keep manual selection");
        system=true;
        open=true;
        panel.Inspect();
        Check(!button("Apply").IsEnabled,"running client blocks setup");
        Check(shown("Global"),"system proxy note");
        Save(win,"manual-en");
        Save(win,"narrow-en",430);
        menu(1);
        Save(win,"manual-dark");
        menu(1);
        Wait(panel.RunPrimary());
        Check(tests==0 && clean(),"no implicit testing or writes");
        open=false;
        system=false;
        panel.Inspect();
        status=TestStatus.Tls;
        ClickPrimary(button("Apply"));
        Check(tests==1 && clean(),"fresh test on apply and no changes on TLS failure");
        Check(action()=="Retry" && label("Headline").Contains("apply") && label("Profile")=="Pending","write retry tells user it saves");
        Save(win,"failure-en");
        click("LanguageButton");
        Check(action()=="重新测试" && label("Headline").Contains("继续配置"),"retry keeps intention on language switch");
        status=TestStatus.Valid;
        var retry=panel.RunPrimary();
        Check(!button("Apply").IsEnabled && !button("Refresh").IsEnabled,"ignore repeated clicks during test");
        Wait(panel.RunPrimary());
        Wait(retry);
        Check(tests==2 && cfg.CanUndo && action()=="测试连接","configuration retry saves on success exactly once");
        Check(File.ReadAllText(cfg.Profile).Contains("127.0.0.1:24567") &&
              File.ReadAllText(cfg.EnvFile).Contains("HTTPS_PROXY=\"http://127.0.0.1:24567\""),"write both files");
        string web=File.ReadAllText(cfg.Profile),env=File.ReadAllText(cfg.EnvFile);
        open=true;
        panel.Inspect();
        Check(button("Apply").IsEnabled && action()=="测试连接" && !button("Undo").IsEnabled,"test while app runs");
        status=TestStatus.Rejected;
        ClickPrimary(button("Apply"));
        Check(tests==3 && action()=="重新测试" && label("Headline").Contains("只检查"),"test retry intent");
        status=TestStatus.Valid;
        ClickPrimary(button("Apply"));
        Check(tests==4 && action()=="测试连接" && label("Connection").Contains("235 ms"),"read-only retry");
        Check(File.ReadAllText(cfg.Profile)==web && File.ReadAllText(cfg.EnvFile)==env && confirms==0,"test does not alter settings");
        open=false;
        panel.Inspect();
        // An external change after the button was displayed must never turn Test into Apply.
        File.WriteAllText(cfg.Profile,original);
        Wait(panel.RunPrimary());
        Check(tests==5 && File.ReadAllText(cfg.Profile)==original && File.ReadAllText(cfg.EnvFile)==env,"stale test remains read-only");
        File.WriteAllText(cfg.Profile,web);
        panel.Inspect();
        panel.Revert();
        Check(clean() && action()=="一键配置","reset after undo");
        status=TestStatus.Tls;
        Wait(panel.RunPrimary());
        Check(action()=="重新测试","failed setup produces retry");
        click("Refresh");
        Check(action()=="一键配置" && clean(),"refresh clears retry without implicit test");
        status=TestStatus.Valid;
        during=()=>{pid++;};
        Wait(panel.RunPrimary());
        Check(clean(),"listener changed while testing");
        during=()=>{open=true;};
        Wait(panel.RunPrimary());
        Check(clean(),"app started while testing");
        open=false;
        panel.Inspect();
        during=()=>File.WriteAllText(cfg.EnvFile,"K=V");
        Wait(panel.RunPrimary());
        Check(File.ReadAllText(cfg.EnvFile)=="K=V" && !cfg.CanUndo,"user edited a file");
        File.WriteAllText(cfg.EnvFile,"HTTP_PROXY=http://localhost:1000\r\n");
        accepted=false;
        during=()=>{};
        Wait(panel.RunPrimary());
        Check(confirms==2 && tests==9 && !cfg.CanUndo,"cancel overwrite");
        File.Delete(cfg.EnvFile);
        accepted=true;
        Wait(panel.RunPrimary());
        Check(button("Apply").IsEnabled && button("Undo").IsEnabled && action()=="测试连接","idempotent state");
        Check(dot("Profile")==color("Active") && dot("Env")==color("Active"),"complete status");
        Save(win,"done-zh",665,2);
        click("LanguageButton");
        Check(action()=="Test connection","English read-only action");
        Save(win,"done-en");
        click("LanguageButton");
        menu(1);
        Check(dot("Profile")==color("Active") && dot("Env")==color("Active"),"status follows dark theme");
        Save(win,"done-dark",665,2);
        pid=0;
        samples.Clear();
        click("Refresh");
        Check(!button("Apply").IsEnabled && button("Undo").IsEnabled,"offline undo is available");
        accepted=false;
        panel.Revert();
        Check(cfg.CanUndo,"cancel undo");
        accepted=true;
        panel.Revert();
        Check(clean() && tests==10,"undo does not probe");
        Check(action()=="一键配置" && label("Env")=="待配置","undo resets action");
        ((RadioButton)win.FindName("Auto")).IsChecked=true;
        Check(shown("Choices") && label("Connection")=="待检测" && !button("Apply").IsEnabled,
              "no detected port after returning to automatic mode");
        Check(clean() && tests==10,"no writes on display changes");
        win.Close();
        app.Shutdown();
        File.Delete(cfg.Profile);
        Directory.Delete(dir,false);
        Console.WriteLine("UI checks passed: "+checks);
    }
    // Explicit, read-only integration check. Never run by the default test suite or CI.
    static int Probe(string[] args)
    {
        int port;
        if (args.Length!=2 || args[0]!="--probe" || !Int32.TryParse(args[1],out port)) return 2;
        var selected=Discovery.Find().SingleOrDefault(c=>c.Confirmed && c.Port==port);
        if (selected==null || Discovery.Owner(port)!=selected.Pid) return 3;
        var r=ProxyTest.Run(port,selected.Pid);
        Console.WriteLine("{0} 127.0.0.1:{1} {2} {3}ms",selected.Product,port,r.Status,r.Milliseconds);
        return r.Usable(port,Discovery.Owner(port)) ? 0 : 4;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try {
            if (args.Length!=0) return Probe(args);
            DiscoveryTests.Run();
            SettingsTests.Run();
            NetworkTests.Run();
            Ui();
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
