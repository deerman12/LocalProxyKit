using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

internal sealed partial class Panel
{
    const string Normal="Text", Warning="Warning", Good="Good";
    bool night, help;
    readonly MenuItem helpMenu=new MenuItem { InputGestureText="F1" };
    readonly MenuItem themeMenu=new MenuItem { InputGestureText="Ctrl+D" };

    void Paint(string name, string light, string dark)
    {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(night ? dark : light));
        brush.Freeze();
        Window.Resources[name]=brush;
    }

    void Palette()
    {
        Paint("Page","#F3F4F3","#151715");
        Paint("Card","#FFFFFF","#222523");
        Paint("Badge","#E9EAE9","#353B37");
        Paint("Text","#080908","#F4F6F3");
        Paint("Primary","#111111","#F4F6F3");
        Paint("Inverse","#FFFFFF","#181B19");
        Paint("Muted","#686A68","#BBC1BC");
        Paint("Shield","#808280","#B6C0B8");
        Paint("Field","#F8F8F8","#2D322F");
        Paint("Track","#F3F4F3","#343935");
        Paint("Green","#71CB5B","#83D96C");
        Paint("Active","#65CD51","#82DB6B");
        Paint("Neutral","#B1B2B1","#87918B");
        Paint("BorderColor","#EBECEB","#414942");
        Paint("Good","#236A2D","#A3E5A7");
        Paint("SuccessBg","#E3F4E0","#243E2D");
        Paint("Warning","#924A11","#FFCA89");
        Paint("Alert","#D98224","#FFB860");
        Paint("WarningBg","#FFF0DA","#473523");
        Paint("Veil","#6E746C","#E8EEE6");
        ThemeLabel();
    }

    void ThemeLabel()
    {
        themeMenu.Header=night ? T("浅色模式","Light mode") : T("深色模式","Dark mode");
    }

    void InitView()
    {
        Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width);
        Palette();
        var version=typeof(Panel).Assembly.GetName().Version;
        var badge=Get<TextBlock>("Version");
        badge.Text="v"+version.ToString(2);
        badge.ToolTip=version.ToString(3);
        var logo=Get<Button>("Logo");
        var menu=new ContextMenu { FontSize=14, PlacementTarget=logo, Placement=PlacementMode.Bottom };
        menu.Items.Add(helpMenu);
        menu.Items.Add(themeMenu);
        logo.ContextMenu=menu;
        logo.Click+=(s,e)=>menu.IsOpen=true;
        themeMenu.Click+=(s,e)=>{ night=!night; Palette(); };
        helpMenu.Click+=(s,e)=>ShowHelp(!help);
        Get<StackPanel>("Shell").SizeChanged+=(s,e)=>{
            if (e.WidthChanged) Layout(e.NewSize.Width);
        };
        Layout(Window.Width-59);
        Get<Button>("Back").Click+=(s,e)=>ShowHelp(false);
        Window.PreviewKeyDown+=(s,e)=>{
            if (busy || e.IsRepeat) return;
            if(e.Key==Key.F1 || (help && e.Key==Key.Escape)) {
                ShowHelp(!help);
                e.Handled=true;
            } else if(e.Key==Key.D && Keyboard.Modifiers==ModifierKeys.Control) {
                night=!night;
                Palette();
                e.Handled=true;
            }
        };
    }

    void Layout(double width)
    {
        bool narrow=width<510;
        Get<TextBlock>("Brand").FontSize=width<404 ? 22:26;
        Get<TextBlock>("Privacy").FontSize=width<430 ? 14:16;
        var refresh=Get<Button>("Refresh");
        refresh.MinWidth=narrow ? 43:137;
        refresh.Padding=new Thickness(narrow ? 0:13,0,narrow ? 0:13,0);
        Get<TextBlock>("RefreshLabel").Visibility=narrow ? Visibility.Collapsed:Visibility.Visible;
        Get<Canvas>("RefreshIcon").Margin=new Thickness(0,0,narrow ? 0:11,0);
    }

    void HeaderText()
    {
        helpMenu.Header=help ? T("返回配置","Back to setup") : T("使用帮助","Help");
        var logo=Get<Button>("Logo");
        logo.ToolTip=T("使用帮助 (F1) 和外观 (Ctrl+D)","Help (F1) and appearance (Ctrl+D)");
        AutomationProperties.SetName(logo,(string)logo.ToolTip);
        string refresh=T("重新检测","Refresh");
        Get<TextBlock>("RefreshLabel").Text=refresh;
        AutomationProperties.SetName(Get<Button>("Refresh"),refresh);
        Get<Button>("Refresh").ToolTip=T("重新识别本机端口，不发起网络测试。","Check local ports without a network test.");
        undo.Content=T("撤销配置","Undo");
    }

    void ShowHelp(bool value)
    {
        if(busy) return;
        help=value;
        Get<StackPanel>("Home").Visibility=value?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("HelpPage").Visibility=value?Visibility.Visible:Visibility.Collapsed;
        HeaderText();
        Get<ScrollViewer>("Scroll").ScrollToTop();
        if (value) Get<Button>("Back").Focus();
        else Get<Button>("Logo").Focus();
    }
    void HelpText()
    {
        Get<TextBlock>("HelpTitle").Text=T("为 Codex 配置独立代理","Set up a local proxy for Codex");
        var steps=Get<StackPanel>("Steps");
        steps.Children.Clear();
        AddStep(steps,T("准备本机代理","Start your local proxy"),
            T("先打开一次商店版 Codex，再从托盘退出 ChatGPT、Codex，关闭 Codex 命令行。保持代理软件运行，无需打开系统代理或 TUN。",
              "Open Codex from the Microsoft Store installation once. Quit ChatGPT and Codex from the tray and close Codex CLI sessions. Leave your proxy running. System proxy and TUN are optional."));
        AddStep(steps,T("核对软件和端口","Choose a port"),
            T("选择可信的代理，或手动输入本机 HTTP 或混合端口。不支持纯 SOCKS、控制端口或需要密码的代理。",
              "Select a trusted proxy or type an HTTP or mixed port. Use an unauthenticated port on 127.0.0.1. Avoid control and SOCKS-only ports."));
        AddStep(steps,T("一键配置","Apply settings"),
            T("「一键配置」会通过所选端口验证与 chatgpt.com 的 TLS 连接，通过后才备份并更新需要修改的文件。完成后请从原版图标启动 Codex。",
              "Apply checks TLS to chatgpt.com through your port before backing up and changing files. Open Codex from its original icon."));
        AddStep(steps,T("测试与重试","Test and retry"),
            T("已配置时，「测试连接」只验证连接，不写入文件。测试失败后，「重新测试」会继续上次操作。配置时重试通过会保存，单独测试时重试不会写入。",
              "Test connection is read-only. Retry repeats the original action. After a failed setup it saves on success. After a failed connection check it only tests."));
        AddStep(steps,T("更换端口或撤销","Change ports or undo"),
            T("退出客户端及命令行后点「撤销配置」，再选择新端口。撤销只恢复有对应备份的代理项。备份可能含密钥，请勿分享。Codex 启动的子进程可能继承代理变量。",
              "Quit the desktop app and CLI before using Undo. Only backed-up proxy entries can be restored. Keep backups private. Child processes may inherit Codex proxy variables."));
        Get<Button>("Back").Content=T("返回配置","Back to setup");
    }
    void AddStep(StackPanel target,string title,string detail)
    {
        var step=new DockPanel { Margin=new Thickness(0,19,0,0) };
        var label=new TextBlock { Text=(target.Children.Count+1).ToString(CultureInfo.InvariantCulture),
            FontSize=14,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=HorizontalAlignment.Center };
        var number=new Border { Width=32,Height=32,CornerRadius=new CornerRadius(16),Child=label,
            Margin=new Thickness(0,0,15,0), VerticalAlignment=VerticalAlignment.Top };
        number.SetResourceReference(Border.BackgroundProperty,"Field");
        var body=new StackPanel();
        body.Children.Add(new TextBlock { Text=title,FontWeight=FontWeights.SemiBold,FontSize=16 });
        body.Children.Add(new TextBlock { Text=detail, Margin=new Thickness(0,4,0,0), Style=(Style)Window.FindResource("Note") });
        step.Children.Add(number);
        step.Children.Add(body);
        target.Children.Add(step);
    }


    void State(string name,string message,string tone=Normal)
    {
        var label=Get<TextBlock>(name);
        label.Text=message;
        label.SetResourceReference(TextBlock.ForegroundProperty,tone==Warning?Warning:Normal);
        Get<Ellipse>(name+"Dot").SetResourceReference(Shape.FillProperty,
            tone==Good ? "Active":tone==Warning ? "Alert":"Neutral");
    }

    void Guide(string title,string hint,bool warn=false,bool done=false)
    {
        var guide=Get<Border>("Guide");
        guide.Visibility=Visibility.Visible;
        guide.SetResourceReference(Border.BackgroundProperty,warn?"WarningBg":done?"SuccessBg":"Card");
        var headline=Get<TextBlock>("Headline");
        headline.Text=title;
        headline.SetResourceReference(TextBlock.ForegroundProperty,warn?Warning:done?Good:Normal);
        Get<TextBlock>("Hint").Text=hint;
    }

    void FileState(string key,bool? matched)
    {
        State(key, !matched.HasValue?T("待检测","Not checked"):matched.Value?T("已匹配","Matches"):T("待配置","Pending"),
              matched==true?Good:Normal);
    }
}
