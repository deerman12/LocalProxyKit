using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;

internal sealed partial class Panel
{
    internal readonly Window Window;
    readonly Services services;
    readonly Configuration config;
    readonly ComboBox choices;
    readonly TextBox portBox;
    readonly RadioButton manual;
    readonly Button apply, undo;
    bool primaryWrites, lastWasWrite, needsRefresh;
    readonly DispatcherTimer delay = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
    List<Candidate> items = new List<Candidate>();
    TestResult last;
    bool updating, busy, closed, scanError;

    static string T(string zh,string en) { return Lang.Pick(zh,en); }
    TControl Get<TControl>(string name) where TControl:class { return (TControl)Window.FindName(name); }
    internal Panel(Configuration cfg, Services svc)
    {
        config=cfg;
        services=svc;
        using (var input=typeof(Panel).Assembly.GetManifestResourceStream("Window.xaml"))
            Window=(Window)XamlReader.Load(input);
        Window.MaxHeight=SystemParameters.WorkArea.Height;
        choices=Get<ComboBox>("Choices");
        portBox=Get<TextBox>("Port");
        manual=Get<RadioButton>("Manual");
        apply=Get<Button>("Apply");
        undo=Get<Button>("Undo");
        InitView();
        Localize();
        Reload();
        apply.Click+=async (s,e)=>await RunPrimary();
        undo.Click+=(s,e)=>Revert();
        Get<Button>("Refresh").Click+=(s,e)=>Reload();
        Get<Button>("LanguageButton").Click+=(s,e)=>{
            Lang.English=!Lang.English;
            Localize();
            Populate(choices.SelectedIndex);
            Inspect();
        };
        Get<RadioButton>("Auto").Checked+=(s,e)=>ModeChanged();
        manual.Checked+=(s,e)=>ModeChanged();
        choices.SelectionChanged+=(s,e)=>{ if(!updating) { needsRefresh=false; last=null; Inspect(); } };
        delay.Tick+=(s,e)=>Inspect();
        portBox.TextChanged+=(s,e)=>{
            Get<TextBlock>("Placeholder").Visibility=portBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            needsRefresh=false;
            last=null;
            apply.IsEnabled=false;
            delay.Stop(); delay.Start();
        };
        Window.Activated+=(s,e)=>Inspect(true);
        Window.Closed+=(s,e)=>{ closed=true; delay.Stop(); };
    }

    void Localize()
    {
        Get<Button>("LanguageButton").Content=T("English","简体中文");
        HeaderText();
        ThemeLabel();
        HelpText();
        Get<RadioButton>("Auto").Content=T("自动识别","Auto-detect");
        manual.Content=T("手动输入","Manual");
        Get<TextBlock>("Placeholder").Text=T("输入端口","Enter port");
        Get<TextBlock>("ConnectionLabel").Text=T("代理连接","Proxy connection");
        Get<TextBlock>("ClientLabel").Text=T("Codex 桌面端","Codex desktop");
        Get<TextBlock>("ProfileLabel").Text=T("客户端代理","App proxy");
        Get<TextBlock>("EnvLabel").Text=T("后端代理（.env）","Backend (.env)");
        Get<TextBlock>("Privacy").Text=T("仅修改 Codex 配置，自动备份，不改系统代理。",
            "Only Codex settings change. Local backups. System proxy untouched.");
        AutomationProperties.SetName(choices,T("选择本机代理","Choose a local proxy"));
        AutomationProperties.SetName(portBox,T("本机 HTTP 或混合端口","Local HTTP or mixed port"));
    }
    void Reload()
    {
        needsRefresh=false;
        last=null;
        scanError=false;
        try { items=services.Scan(); }
        catch { items=new List<Candidate>(); scanError=true; }
        Populate(items.Count==1 && items[0].Confirmed ? 1 : 0);
        Inspect();
    }
    void Populate(int index)
    {
        updating=true;
        choices.Items.Clear();
        choices.Items.Add(items.Count==0
            ? T("未识别到可用端口","No local proxy identified")
            : T("请选择要使用的代理和端口","Select a proxy and port"));
        foreach (var item in items) {
            string product=item.Product=="Other" ? T("其他代理","Other proxy") : item.Product;
            choices.Items.Add(product+"   ·   127.0.0.1:"+item.Port);
        }
        choices.SelectedIndex=Math.Max(0,Math.Min(items.Count,index));
        choices.IsEnabled=items.Count>0;
        updating=false;
    }
    bool Manual { get { return manual.IsChecked==true; } }
    void ModeChanged()
    {
        needsRefresh=false;
        last=null;
        choices.Visibility=Manual ? Visibility.Collapsed : Visibility.Visible;
        Get<Border>("PortInput").Visibility=Manual ? Visibility.Visible : Visibility.Collapsed;
        if(Manual) { portBox.Focus(); portBox.SelectAll(); }
        Inspect();
    }
    Candidate Selected()
    {
        return !Manual && choices.SelectedIndex>0 && choices.SelectedIndex<=items.Count
            ? items[choices.SelectedIndex-1] : null;
    }
    int CurrentOwner(int port)
    {
        int pid=services.Owner(port);
        var item=Selected();
        if(item!=null && pid>0 && item.Pid!=pid)
            throw new InvalidOperationException(Lang.TestError(TestStatus.Changed));
        return pid;
    }
    int Port()
    {
        if(!Manual) return Selected()==null ? 0 : Selected().Port;
        int p;
        string text=portBox.Text.Trim();
        return text.Length<=5 && text.All(c=>c>='0' && c<='9') && Int32.TryParse(text,out p) && p>=1 && p<=65535 ? p : 0;
    }
    void DescribeSelection()
    {
        var selected=Selected();
        string hint;
        if(Manual) hint=T("仅支持无需认证的本机代理。请勿使用纯 SOCKS5 或控制端口。",
            "Use a proxy without authentication. Avoid SOCKS-only and control ports.");
        else if(selected!=null && !selected.Confirmed)
            hint=T("请与代理软件核对端口。未验证前不会写入配置。","Check this port in the proxy app. A successful test is required.");
        else hint=T("支持 Clash Verge、FlClash 和 v2rayN，其他代理可手动输入。",
            "Clash Verge, FlClash and v2rayN. Use Manual for other proxies.");
        var tip=Get<TextBlock>("PortTip");
        tip.Text=hint;
        tip.Visibility=Manual || (selected!=null && !selected.Confirmed) ? Visibility.Visible:Visibility.Collapsed;
    }

    void Primary(bool write, bool retry, bool enabled)
    {
        // Capture the intent displayed to the user. A connection check must never turn
        // into a write just because a profile changes before or during the click.
        primaryWrites=write;
        apply.Content=retry ? T("重新测试","Retry") : write ? T("一键配置","Apply") : T("测试连接","Test connection");
        apply.ToolTip=write
            ? T("通过所选代理测试 chatgpt.com，成功后备份并写入 Codex 配置。",
                "Check chatgpt.com through the selected proxy. Back up and apply settings only on success.")
            : T("通过所选代理测试 chatgpt.com，不写入配置。","Check chatgpt.com through this proxy without saving.");
        AutomationProperties.SetHelpText(apply,(string)apply.ToolTip);
        apply.IsEnabled=enabled;
    }

    internal void Inspect(bool activating=false)
    {
        if(busy || closed) return;
        bool wasReadOnly=!primaryWrites;
        delay.Stop();
        Primary(true,false,false);
        undo.IsEnabled=false;
        Get<Border>("Guide").Visibility=Visibility.Collapsed;
        DescribeSelection();
        string pending=T("待检测","Not checked");
        FileState("Profile",null);
        FileState("Env",null);
        State("Client",pending);
        State("Connection",pending);
        var global=Get<TextBlock>("Global");
        bool system=false;
        try { system=services.SystemProxy(); } catch { }
        global.Visibility=system ? Visibility.Visible : Visibility.Collapsed;
        global.Text=T("Windows 系统代理或脚本已开启，其他应用也可能受影响。",
                      "Windows proxy or PAC settings may affect other apps.");
        try {
            int port=Port();
            bool running=services.ClientOpen();
            bool installed=File.Exists(config.Profile) && Directory.Exists(Path.GetDirectoryName(config.EnvFile));
            bool hasBackup=config.CanUndo;
            undo.IsEnabled=!running && hasBackup;
            State("Client",!installed ? T("未找到配置","No profile") :
                running ? T("正在运行","Running") : T("已退出","Closed"),running || !installed ? Warning : Good);
            if(port==0) {
                if(Manual) Guide(T("请输入本机端口","Enter the local port"),T("在代理软件中查看 HTTP 或混合端口，范围为 1 到 65535。",
                    "Use the HTTP or mixed port shown in your proxy app (1–65535)."),true);
                else if(items.Count>0) Guide(T("请选择代理","Select a proxy"),T("请在上方列表里选择你正在使用的本机端口。","Choose the local proxy and port you use from the list."));
                else Guide(scanError ? T("自动识别失败","Detection unavailable") : T("未检测到代理","No proxy detected"),
                    T("先打开代理软件再点「重新检测」，或手动输入本机 HTTP 端口。","Start your proxy app and refresh, or enter its HTTP port manually."),true);
                return;
            }
            int pid=CurrentOwner(port);
            if(last!=null && (last.Port!=port || last.Pid!=pid)) last=null;
            bool valid=last!=null && last.Usable(port,pid);
            bool failed=last!=null && last.Status!=TestStatus.Valid;
            if(pid<=0) State("Connection",T("端口不可用","Port unavailable"),Warning);
            else if(valid) State("Connection",T("已通过","Passed")+" · "+last.Milliseconds+" ms",Good);
            else if(failed) State("Connection",T("测试失败","Test failed"),Warning);
            else State("Connection",T("已监听，待测试","Listening, untested"));
            Configuration.Plan plan;
            try { plan=config.Prepare(port,false); }
            catch (Exception ex) {
                Guide(T("请先检查当前配置","Check your current setup"),Lang.Failure(ex),true);
                return;
            }
            bool web=plan.Changes(config.Profile), env=plan.Changes(config.EnvFile);
            FileState("Profile",!web);
            FileState("Env",!env);
            bool write=plan.Files.Count!=0;
            // Activation can precede the mouse-up that completes a click on Test.
            // Never let that same click start a newly available write.
            if(activating && wasReadOnly && write) needsRefresh=true;
            if(!write) needsRefresh=false;
            if(needsRefresh) {
                Guide(T("配置状态已改变","Settings changed"),
                    T("请先点「重新检测」并核对代理端口，再进行配置。","Refresh and confirm the port before applying changes."),true);
                return;
            }
            // If an external change alters what a new click would do, drop Retry
            // and name the new action explicitly.
            if(failed && lastWasWrite!=write) {
                last=null;
                failed=false;
                State("Connection",T("已监听，待测试","Listening, untested"));
            }
            Primary(write,failed,pid>0 && (!write || !running));
            if(pid<=0) Guide(T("请检查本机端口","Check the local port"),
                T("确认代理正在运行，并选择 HTTP 或混合端口。","Start the proxy and select its HTTP or mixed port."),true);
            else if(write && running) Guide(T("请先退出 ChatGPT 和 Codex","Close ChatGPT and Codex"),
                T("保存工作后从托盘退出应用，关闭 Codex 命令行，再重新检测。","Quit from the tray, close Codex CLI and refresh."),true);
            else if(failed) Guide(write ? T("测试失败，重试通过后将继续配置","Retry will apply settings if the test passes")
                                        : T("测试失败，重试只检查连接","Retry checks the connection only"),
                Lang.TestError(last.Status),true);
            else if(!write && !hasBackup) Guide(T("配置已匹配","Settings match"),
                T("可以照常启动 Codex。未找到对应备份，无法自动撤销。","Open Codex as usual. No backup is available for undo."),false,true);
            else if(plan.Replaces) Guide(T("发现其他本机代理端口","Existing local port detected"),
                T("更新 .env 中的本机代理地址前会请你确认。","You will be asked before changing local proxy entries in .env."),true);
        } catch(Exception ex) {
            Guide(T("无法完成检查","Check unavailable"),Lang.Failure(ex),true);
        }
    }
    void SetBusy(bool value)
    {
        busy=value;
        foreach(string id in new[]{"Refresh","Logo","LanguageButton","Auto","Manual","Port"})
            Get<UIElement>(id).IsEnabled=!value;
        choices.IsEnabled=!value && items.Count>0;
        if(value) {
            delay.Stop();
            apply.IsEnabled=undo.IsEnabled=false;
        }
    }
    internal async Task RunPrimary()
    {
        if(busy || closed || !apply.IsEnabled) return;
        bool write=primaryWrites;
        int port=Port();
        if(port==0) { Inspect(); return; }
        string error=null;
        bool saved=false;
        SetBusy(true);
        try {
            int pid=CurrentOwner(port);
            if(pid<=0) throw new InvalidOperationException(Lang.TestError(TestStatus.Unavailable));
            Configuration.Plan plan=null;
            if(write) {
                if(services.ClientOpen()) return;
                plan=config.Prepare(port,false);
                if(plan.Files.Count==0) return;
                if(plan.Replaces && !services.Confirm(Window,T(
                    "将备份并更新 .env 中已有的本机代理地址。继续使用 ",
                    "Back up and update existing local proxy entries in .env to ")+Settings.Endpoint(port)+"?")) return;
            }
            if(CurrentOwner(port)!=pid) throw new InvalidOperationException(Lang.TestError(TestStatus.Changed));
            last=null;
            State("Connection",T("正在测试…","Testing…"));
            lastWasWrite=write;
            apply.Content=T("正在测试…","Testing…");
            Guide(T("正在验证代理","Verifying proxy"),
                T("正在连接 chatgpt.com，最多约 10 秒。","Checking TLS to chatgpt.com. Allow up to 10s."));
            last=await Task.Run(()=>services.Test(port,pid));
            if(closed) return;
            if(CurrentOwner(port)!=pid || Port()!=port)
                throw new InvalidOperationException(Lang.TestError(TestStatus.Changed));
            if(!last.Usable(port,pid)) return;
            if(write) {
                if(!plan.SameAs(config.Prepare(port,false)))
                    throw new InvalidOperationException(T("配置文件已变化，请重新检测。","Files changed. Refresh before applying."));
                Configuration.Commit(plan,()=>{
                    if(CurrentOwner(port)!=pid || !last.Usable(port,pid))
                        throw new InvalidOperationException(Lang.TestError(TestStatus.Changed));
                    return services.ClientOpen();
                });
                saved=true;
            }
        } catch(Exception ex) { error=Lang.Failure(ex); }
        finally {
            if(!closed) {
                SetBusy(false);
                Inspect();
                if(error!=null) Guide(T("操作未完成","Could not finish"),error,true);
                else if(saved) Guide(T("配置已保存","Settings saved"),
                    T("保持代理软件运行，直接从原版图标打开 Codex。","Keep the proxy app running and open Codex from its original icon."),false,true);
            }
        }
    }
    internal void Revert()
    {
        if(busy || closed || !undo.IsEnabled) return;
        SetBusy(true);
        string error=null;
        bool undone=false;
        try {
            var plan=config.Prepare(0,true);
            string targets=String.Join(", ",plan.Files.Select(item=>Path.GetFileName(item.Path)));
            if(plan.Files.Count==0 || !services.Confirm(Window,T("将根据本地备份撤销以下文件的代理设置，保留其他内容。继续吗？",
                "Undo proxy settings in the following backed-up files and keep other settings?")+"\n\n"+targets)) return;
            if (!plan.SameAs(config.Prepare(0,true)))
                throw new InvalidOperationException(T("文件已变化，请重新检测。","Files changed. Refresh and try again."));
            Configuration.Commit(plan,services.ClientOpen);
            last=null;
            undone=true;
        } catch(Exception ex) { error=Lang.Failure(ex); }
        finally {
            SetBusy(false);
            Inspect();
            if(error!=null) Guide(T("撤销未完成","Could not undo"),error,true);
            else if(undone) Guide(T("已撤销配置","Changes undone"),
                T("已恢复所选备份对应的代理设置。","Restored the proxy settings covered by the listed backups."),false,true);
        }
    }
}
