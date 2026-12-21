using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MusicBell.Core.Models;
using MusicBell.Core.Services;
using MusicBell.App.Helpers;
using Forms = System.Windows.Forms;

namespace MusicBell.App.Views;

public partial class SettingsView : UserControl
{
    private bool _loading;
    private bool _sectionLoading;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncFromConfig();
    }

    public void SyncFromConfig()
    {
        _loading = true;
        try
        {
            var app = App.Current;
            var cfg = app.Storage.Config;

            SwAutoStart.IsChecked = cfg.AutoStart;
            RefreshAutoStartHint();
            SwSilentStart.IsChecked = cfg.SilentStart;
            SwTray.IsChecked = cfg.MinimizeToTray;
            SwMinimizeOnClose.IsChecked = cfg.MinimizeOnClose;
            SwNotify.IsChecked = cfg.ShowNotification;
            SwToast.IsChecked = cfg.ShowToast;
            SwRequesterRequired.IsChecked = cfg.RequesterRequired;
            DefaultTimeBox.Text = cfg.DefaultTime;
            MaxDaysBox.Text = cfg.MaxScheduleDaysAhead.ToString(CultureInfo.InvariantCulture);

            NetEaseBox.Text = cfg.NetEasePath ?? cfg.NetEasePathResolved ?? "";
            BoxX.Text = cfg.SearchBoxX.ToString("0.###", CultureInfo.InvariantCulture);
            BoxY.Text = cfg.SearchBoxY.ToString("0.###", CultureInfo.InvariantCulture);
            DelayBox.Text = cfg.KeyDelayMs.ToString(CultureInfo.InvariantCulture);
            AdvanceBox.Text = cfg.AdvanceSeconds.ToString(CultureInfo.InvariantCulture);
            SwSearch.IsChecked = cfg.PlayViaSearch;
            SwFront.IsChecked = cfg.BringNetEaseToFront;
            SwClip.IsChecked = cfg.RestoreClipboard;
            SwAutoPlay.IsChecked = cfg.AutoPlayFirst;
            SwNowPlaying.IsChecked = cfg.OpenNowPlaying;
            SwCloseAfter.IsChecked = cfg.AutoCloseAfterPlay || cfg.CloseNetEaseAfterPlay;
        CloseDelayBox.Text = Math.Clamp(cfg.AutoCloseDelaySeconds, 0, 120).ToString();

            ThemeDark.IsChecked = cfg.Theme == ThemeService.Dark;
            ThemeLight.IsChecked = cfg.Theme == ThemeService.Light;
            ThemeSystem.IsChecked = cfg.Theme == ThemeService.System;

            SwBlockClass.IsChecked = cfg.BlockDuringClass;
            SwCloseOnClass.IsChecked = cfg.CloseOnClass;
            CloseLeadBox.Text = cfg.CloseLeadSeconds.ToString(CultureInfo.InvariantCulture);
            SwStopBuiltin.IsChecked = cfg.StopBuiltinOnClass;
            SwCloseClient.IsChecked = cfg.CloseClientOnClass;
            SwCloseBili.IsChecked = cfg.CloseBiliTabOnClass;
            ClassStatusText.Text = DescribeClassSchedule(cfg);

            ModeAuto.IsChecked = cfg.PlaybackMethod == PlaybackMethods.Auto;
            ModeBuiltin.IsChecked = cfg.PlaybackMethod == PlaybackMethods.Builtin;
            ModeClient.IsChecked = cfg.PlaybackMethod == PlaybackMethods.Client;
            CookieBox.Text = cfg.MusicCookie ?? "";
            RefreshBiliHint();
            SwBiliMaximize.IsChecked = cfg.BiliMaximize;
            SwBiliFullscreen.IsChecked = cfg.BiliPageFullscreen;
            RefreshStepsText();

            SwOwnedOnly.IsChecked = cfg.CloseOwnedOnly;
            SwCloseOnExit.IsChecked = cfg.CloseClientOnExit;
            SwCloseBiliOnExit.IsChecked = cfg.CloseBiliOnExit;

            LyricScaleBar.Value = Math.Clamp(cfg.LyricScale, 1.0, 2.4);
            LyricScaleText.Text = (int)Math.Round(cfg.LyricScale * 100) + "%";
            var shownVolume = cfg.PlayerMuted ? 0 : cfg.PlayerVolume;
            VolSlider.Value = Math.Clamp(shownVolume, 0, 1);
            VolValueText.Text = (int)Math.Round(shownVolume * 100) + "%";
            SwMuted.IsChecked = cfg.PlayerMuted;
            RefreshAccountHint();
            AboutVersionText.Text = "v" + App.VersionString() + " · Chen_yang_LT";
            SwUpdate.IsChecked = cfg.CheckUpdateOnStart;
            RepoBox.Text = cfg.GitHubRepo ?? "ChenyangLT/MusicBell";

            DataDirText.Text = app.Storage.DataDir;
            LogPathText.Text = AppPaths.LogDir(app.Storage.DataDir);
            SwProtocol.IsChecked = cfg.EnableProtocol;
            PluginDirBox.Text = cfg.PluginExportDir ?? DefaultPluginDir();

            var version = PluginExporter.BundledPluginVersion();
            PluginVersionText.Text = version is null
                ? "⚠ 没有找到随程序附带的插件文件（plugin 目录）"
                : "附带插件版本：" + version + " · 与 ClassIsland 2.1.x 匹配";
            RefreshPasswordHint();
        }
        finally
        {
            _loading = false;
        }
    }

    private static string DefaultPluginDir()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Path.Combine(desktop, "MusicBell 插件");
    }

    private void Save() => App.Current.Storage.SaveConfig();

    /// <summary>把开机自启的真实状态写在开关下面，省得「开关是开的但其实没生效」。</summary>
    private void RefreshAutoStartHint()
    {
        if (AutoStartHint is null) return;
        var (state, detail) = AutoStartService.Inspect();
        var good = state is AutoStartState.Ok or AutoStartState.FolderOnly;
        AutoStartHint.Text = (good ? "✓ " : "⚠ ") + detail;
        AutoStartHint.Foreground = ThemeService.Brush(good ? "TextFaint" : "Warn");
    }

    private static string DescribeClassSchedule(AppConfig cfg)
    {
        var dir = ClassIslandSchedule.LocateDataDir(cfg.ClassIslandDir);
        if (dir is null) return "还找不到 ClassIsland 的课表，点「自动检测」或手动选择";
        var snap = ClassIslandSchedule.Get(dir, DateTime.Today);
        if (snap is null) return "找到了目录，但读不出今天的课表（检查是否为 2.x 的数据目录）";
        var now = DateTime.Now;
        var current = snap.CurrentClass(now);
        if (current is not null) return $"现在正上 {current.Subject}（{current.Start:HH:mm}-{current.End:HH:mm}）· {snap.PlanName}";
        var next = snap.NextClass(now);
        return next is null
            ? $"今天没有后续课程 · {snap.PlanName}"
            : $"现在没课，下节 {next.Subject} {next.Start:HH:mm} · {snap.PlanName}";
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if ((sender as FrameworkElement)?.Tag is not string mode) return;
        App.Current.ApplyTheme(mode);
        App.Current.Storage.Config.Theme = mode;
        Save();
    }

    private void AutoDetectClass_Click(object sender, RoutedEventArgs e)
    {
        var dir = ClassIslandSchedule.LocateDataDir(null);
        if (dir is null)
        {
            ToastWindow.Show("没找到 ClassIsland", "在设置里手动选一下它的安装目录", "", ToastKind.Error);
            return;
        }
        ClassIslandSchedule.Invalidate();
        ToastWindow.Show("找到了课表", dir, "", ToastKind.Success);
        SyncFromConfig();
    }

    private void ChooseClassDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Forms.FolderBrowserDialog { Description = "选择 ClassIsland 的安装目录" };
        if (dlg.ShowDialog() != Forms.DialogResult.OK) return;
        App.Current.Storage.Config.ClassIslandDir = dlg.SelectedPath;
        Save();
        ClassIslandSchedule.Invalidate();
        SyncFromConfig();
        App.Current.Shell?.RefreshAll();
    }

    private void Repo_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var text = RepoBox.Text.Trim();
        App.Current.Storage.Config.GitHubRepo = string.IsNullOrWhiteSpace(text) ? "ChenyangLT/MusicBell" : text;
        Save();
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        var cfg = App.Current.Storage.Config;
        if (!string.IsNullOrWhiteSpace(RepoBox.Text) && RepoBox.Text.Trim() != cfg.GitHubRepo)
        {
            cfg.GitHubRepo = RepoBox.Text.Trim();
            Save();
        }

        UpdateStatusText.Text = "正在检查…";
        var info = await UpdateChecker.CheckAsync(cfg.GitHubRepo ?? "ChenyangLT/MusicBell", App.VersionString());
        if (info is null)
        {
            UpdateStatusText.Text = "检查失败，稍后再试（也可能是网络连不上 GitHub）";
            return;
        }

        UpdateStatusText.Text = info.HasUpdate
            ? $"有新版 {info.LatestVersion}（当前 {info.CurrentVersion}）"
            : $"已是最新版本（{info.CurrentVersion}）";

        if (info.HasUpdate)
            App.Current.NotifyUpdate(info);
    }

    private void Switch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var tag = (sender as FrameworkElement)?.Tag as string;
        var on = (sender as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked == true;
        var cfg = App.Current.Storage.Config;
        if (tag is null) return;

        switch (tag)
        {
            case "AutoStart":
                cfg.AutoStart = on;
                try
                {
                    var (ok, message) = AutoStartService.Ensure(on);
                    AppLog.Info("开机自启：" + message);
                    RefreshAutoStartHint();
                    if (on && !ok) ToastWindow.Show("自启动没设置成功", message, "可以试试用管理员身份运行一次", ToastKind.Error);
                }
                catch (Exception ex) { ToastWindow.Show("自启动设置失败", ex.Message, "", ToastKind.Error); }
                break;
            case "SilentStart": cfg.SilentStart = on; break;
            case "MinimizeToTray": cfg.MinimizeToTray = on; break;
            case "MinimizeOnClose": cfg.MinimizeOnClose = on; break;
            case "ShowNotification": cfg.ShowNotification = on; break;
            case "ShowToast": cfg.ShowToast = on; break;
            case "RequesterRequired": cfg.RequesterRequired = on; break;
            case "PlayViaSearch": cfg.PlayViaSearch = on; break;
            case "BringNetEaseToFront": cfg.BringNetEaseToFront = on; break;
            case "RestoreClipboard": cfg.RestoreClipboard = on; break;
            case "AutoPlayFirst": cfg.AutoPlayFirst = on; break;
            case "OpenNowPlaying": cfg.OpenNowPlaying = on; break;
            case "AutoCloseAfterPlay":
                cfg.AutoCloseAfterPlay = on;
                cfg.CloseNetEaseAfterPlay = on;
                break;
            case "BlockDuringClass": cfg.BlockDuringClass = on; break;
            case "CloseOnClass": cfg.CloseOnClass = on; break;
            case "StopBuiltinOnClass": cfg.StopBuiltinOnClass = on; break;
            case "CloseClientOnClass": cfg.CloseClientOnClass = on; break;
            case "CloseBiliTabOnClass": cfg.CloseBiliTabOnClass = on; break;
            case "BiliMaximize": cfg.BiliMaximize = on; break;
            case "BiliPageFullscreen": cfg.BiliPageFullscreen = on; break;
            case "CloseOwnedOnly": cfg.CloseOwnedOnly = on; break;
            case "CloseClientOnExit": cfg.CloseClientOnExit = on; break;
            case "CloseBiliOnExit": cfg.CloseBiliOnExit = on; break;
            case "PlayerMuted":
                App.Current.SetMuted(on);
                return; // SetMuted 自己会保存并刷新
            case "CheckUpdateOnStart": cfg.CheckUpdateOnStart = on; break;
            case "EnableProtocol":
                cfg.EnableProtocol = on;
                if (on && !ProtocolService.IsEnabled()) ProtocolService.Register();
                break;
        }

        Save();
    }

    private void RefreshPasswordHint()
    {
        if (PasswordStatusText is null) return;
        var on = PasswordLock.IsEnabled;
        PasswordStatusText.Text = on ? "✓ 已开启：进入设置页需要密码" : "未开启：任何人都能直接进入设置页";
        PasswordStatusText.Foreground = ThemeService.Brush(on ? "Success" : "TextFaint");
        if (BtnSetPassword is not null) BtnSetPassword.Content = on ? "修改密码" : "设置密码";
        if (BtnClearPassword is not null) BtnClearPassword.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetPassword_Click(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        if (PasswordLock.IsEnabled)
        {
            var verify = new Dialogs.PasswordDialog("修改设置密码", "先输入当前密码", true, false) { Owner = owner };
            if (verify.ShowDialog() != true) return;
        }
        var dlg = new Dialogs.PasswordDialog("设置页密码保护", "以后每次进设置页都要先输这个密码", false, true) { Owner = owner };
        if (dlg.ShowDialog() != true) return;
        PasswordLock.Set(dlg.Password!);
        RefreshPasswordHint();
        AppLog.Info("设置页密码保护已开启");
        ToastWindow.Show("密码已设置", "之后进设置页要先输密码", "", ToastKind.Success);
    }

    private void ClearPassword_Click(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        var verify = new Dialogs.PasswordDialog("关闭设置页密码", "先输入当前密码确认关闭", true, false) { Owner = owner };
        if (verify.ShowDialog() != true) return;
        PasswordLock.Clear();
        RefreshPasswordHint();
        AppLog.Info("设置页密码保护已关闭");
        ToastWindow.Show("已关闭密码保护", "设置页现在可直接进入", "", ToastKind.Info);
    }

    private void DefaultTime_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var text = DefaultTimeBox.Text.Trim();
        if (!TimeSpan.TryParseExact(text, @"hh\:mm", CultureInfo.InvariantCulture, out _) &&
            !TimeSpan.TryParseExact(text, @"h\:mm", CultureInfo.InvariantCulture, out _))
        {
            ToastWindow.Show("时间格式不对", "写成 07:50 这样的 24 小时制", "", ToastKind.Error);
            SyncFromConfig();
            return;
        }
        App.Current.Storage.Config.DefaultTime = text;
        Save();
    }

    private void NetEase_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var text = NetEaseBox.Text.Trim();
        App.Current.Storage.Config.NetEasePath = string.IsNullOrWhiteSpace(text) ? null : text;
        Save();
    }

    private void Number_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var tag = (sender as FrameworkElement)?.Tag as string;
        if (tag is null) return;
        var text = ((TextBox)sender).Text.Trim().Replace(',', '.');
        var cfg = App.Current.Storage.Config;

        switch (tag)
        {
            case "SearchBoxX":
            case "SearchBoxY":
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ratio))
                {
                    ToastWindow.Show("比例填个数字", "例如 0.304", "", ToastKind.Error);
                    SyncFromConfig();
                    return;
                }
                var clamped = Math.Clamp(ratio, 0, 1);
                if (tag == "SearchBoxX") cfg.SearchBoxX = clamped;
                else cfg.SearchBoxY = clamped;
                break;
            case "KeyDelayMs":
                if (!int.TryParse(text, out var delay)) { SyncFromConfig(); return; }
                cfg.KeyDelayMs = Math.Clamp(delay, 20, 3000);
                break;
            case "AdvanceSeconds":
                if (!int.TryParse(text, out var adv)) { SyncFromConfig(); return; }
                cfg.AdvanceSeconds = Math.Clamp(adv, 0, 600);
                break;
            case "CloseLeadSeconds":
                if (!int.TryParse(text, out var lead)) { SyncFromConfig(); return; }
                cfg.CloseLeadSeconds = Math.Clamp(lead, 0, 1800);
                break;
            case "AutoCloseDelaySeconds":
                if (!int.TryParse(text, out var acd)) { SyncFromConfig(); return; }
                cfg.AutoCloseDelaySeconds = Math.Clamp(acd, 0, 120);
                break;
            case "MaxScheduleDaysAhead":
                if (!int.TryParse(text, out var md)) { SyncFromConfig(); return; }
                cfg.MaxScheduleDaysAhead = Math.Clamp(md, 0, 3650);
                break;
        }

        Save();
        SyncFromConfig();
    }

    private void NetEase_Detect_Click(object sender, RoutedEventArgs e)
    {
        var guess = NetEaseLocator.GuessPath();
        if (string.IsNullOrWhiteSpace(guess))
        {
            ToastWindow.Show("没找到网易云", "手动点「选择」指定 cloudmusic.exe", "", ToastKind.Error);
            return;
        }
        NetEaseBox.Text = guess;
        App.Current.Storage.Config.NetEasePath = guess;
        Save();
        ToastWindow.Show("找到了网易云", guess, "", ToastKind.Success);
    }

    private void NetEase_Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择网易云音乐的主程序",
            Filter = "cloudmusic.exe|cloudmusic.exe|可执行文件|*.exe",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        NetEaseBox.Text = dialog.FileName;
        App.Current.Storage.Config.NetEasePath = dialog.FileName;
        Save();
    }

    private void TestPlay_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(Window.GetWindow(this)!,
                "会用当前设置打开网易云，在搜索框里搜「周杰伦 晴天」。\n要现在试吗？", "测试播放",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;
        App.Current.PlayExternal("周杰伦 晴天", "测试播放");
    }

    private void OpenDataDir_Click(object sender, RoutedEventArgs e) => OpenFolder(App.Current.Storage.DataDir);

    private void OpenLog_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.LogDir(App.Current.Storage.DataDir));

    private void MoveData_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Forms.FolderBrowserDialog
        {
            Description = "选一个新的配置目录（建议空文件夹或已有 MusicBell 数据的目录）",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;

        try
        {
            App.Current.Storage.MoveDataDir(dialog.SelectedPath);
            SyncFromConfig();
            ToastWindow.Show("配置已迁移", dialog.SelectedPath, "原目录的文件已复制过去", ToastKind.Success);
            OpenFolder(dialog.SelectedPath);
        }
        catch (Exception ex)
        {
            ToastWindow.Show("迁移失败", ex.Message, "", ToastKind.Error);
        }
    }

    private void ResetData_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(Window.GetWindow(this)!,
                $"把数据目录恢复到默认位置？\n{AppPaths.DefaultDataDir}\n\n现有的排歌会被复制过去。",
                "恢复默认目录", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;

        try
        {
            App.Current.Storage.ResetDataDir();
            SyncFromConfig();
            ToastWindow.Show("已恢复默认目录", App.Current.Storage.DataDir, "", ToastKind.Success);
        }
        catch (Exception ex)
        {
            ToastWindow.Show("恢复失败", ex.Message, "", ToastKind.Error);
        }
    }

    private void RegisterProtocol_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ProtocolService.Register();
            ToastWindow.Show("协议已注册", "musicbell:// 现在能叫醒本软件了", "", ToastKind.Success);
        }
        catch (Exception ex)
        {
            ToastWindow.Show("注册失败", ex.Message, "", ToastKind.Error);
        }
    }

    private void CopyLink_Click(object sender, RoutedEventArgs e)
    {
        var url = ProtocolService.BuildPlayUrl("周杰伦 晴天", null, "示例排歌", "classisland");
        try
        {
            Clipboard.SetText(url);
            ToastWindow.Show("已复制", url, "把这个链接填到网易云或别的地方都行", ToastKind.Success);
        }
        catch (Exception ex)
        {
            ToastWindow.Show("复制失败", ex.Message, "", ToastKind.Error);
        }
    }

    private void PluginDir_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var text = PluginDirBox.Text.Trim();
        App.Current.Storage.Config.PluginExportDir = string.IsNullOrWhiteSpace(text) ? null : text;
        Save();
    }

    private void ChoosePluginDir_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Forms.FolderBrowserDialog
        {
            Description = "选择一个文件夹用来放插件文件",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        PluginDirBox.Text = dialog.SelectedPath;
        App.Current.Storage.Config.PluginExportDir = dialog.SelectedPath;
        Save();
    }

    private void ExportPlugin_Click(object sender, RoutedEventArgs e)
    {
        var target = PluginDirBox.Text.Trim();
        if (target.Length == 0) target = DefaultPluginDir();

        try
        {
            var result = PluginExporter.Export(target);
            if (!result.Success)
            {
                ToastWindow.Show("释放插件失败", result.Message, "", ToastKind.Error);
                return;
            }

            App.Current.Storage.Config.PluginExportDir = target;
            Save();
            ToastWindow.Show("插件已释放", result.Message, "在 ClassIsland 里加载它就行", ToastKind.Success);
            if (result.Folder is not null) OpenFolder(result.Folder);
        }
        catch (Exception ex)
        {
            ToastWindow.Show("释放插件失败", ex.Message, "", ToastKind.Error);
        }
    }

    private void PlayMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if ((sender as FrameworkElement)?.Tag is not string mode) return;
        App.Current.Storage.Config.PlaybackMethod = mode;
        Save();
    }

    private void Cookie_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var text = CookieBox.Text.Trim();
        App.Current.Storage.Config.MusicCookie = string.IsNullOrWhiteSpace(text) ? null : text;
        Save();
    }

    private void RefreshStepsText()
    {
        var cfg = App.Current.Storage.Config;
        var steps = cfg.ClientSteps is { Count: > 0 } ? cfg.ClientSteps : DefaultPlaySteps.Create(cfg);
        var head = cfg.ClientSteps is { Count: > 0 } ? "自定义" : "默认";
        var chain = string.Join(" → ", steps.Select(s => string.IsNullOrWhiteSpace(s.Name) ? s.Kind : s.Name).Take(6));
        StepsText.Text = $"{head} {steps.Count} 步 · {chain}";
    }

    private void EditSteps_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Dialogs.PlayStepsWindow { Owner = Window.GetWindow(this) };
        dlg.ShowDialog();
        SyncFromConfig();
    }

    private void ResetSteps_Click(object sender, RoutedEventArgs e)
    {
        App.Current.Storage.Config.ClientSteps = null;
        Save();
        RefreshStepsText();
        ToastWindow.Show("已还原默认流程", "到点会按默认的 7 步走", "", ToastKind.Success);
    }

    // ---------- B 站登录（客户端 → 浏览器 → 内置窗口里登录） ----------
    private void RefreshBiliHint()
    {
        if (BiliCookieText is null) return;
        var cfg = App.Current.Storage.Config;
        var has = !string.IsNullOrWhiteSpace(cfg.BiliCookie);
        BiliCookieText.Text = has
            ? $"已保存 B 站登录信息（{cfg.BiliCookie!.Length} 字符）· 来源：{cfg.BiliCookieSource ?? "未知"}，点「校验」确认还能用"
            : "还没有 B 站登录信息：点「自动提取」从客户端/浏览器取，或点「打开登录」在内置窗口里登一次";
        BiliCookieText.Foreground = ThemeService.Brush(has ? "TextFaint" : "Warn");
    }

    private async void BiliExtract_Click(object sender, RoutedEventArgs e)
    {
        var cfg = App.Current.Storage.Config;
        ToastWindow.Show("正在提取 B 站 Cookie", "先看客户端，再看浏览器", "", ToastKind.Info, 2000);
        BiliCookieExtractor.Result res;
        try
        {
            res = await Task.Run(() => BiliCookieExtractor.Extract(cfg.BiliCookie));
        }
        catch (Exception ex)
        {
            ToastWindow.Show("提取 B 站 Cookie 出错", ex.Message, "点「打开登录」在内置窗口里登一次最稳", ToastKind.Error, 6000);
            return;
        }

        if (!res.Ok)
        {
            RefreshBiliHint();
            ToastWindow.Show("没取到 B 站 Cookie", res.Message, "点「打开登录」在内置窗口里登一次最稳", ToastKind.Error, 6000);
            return;
        }

        cfg.BiliCookie = res.Cookie;
        cfg.BiliCookieSource = res.Source;
        Save();
        RefreshBiliHint();
        var v = await BiliCookieExtractor.ValidateAsync(res.Cookie!);
        ToastWindow.Show(v.Ok ? "B 站：" + v.Message : "Cookie 取到了但没通过校验",
            v.Ok ? res.Source ?? "" : v.Message, "", v.Ok ? ToastKind.Success : ToastKind.Error, 5000);
        RefreshBiliHint();
    }

    private void BiliLogin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var win = new Views.BiliPlayerWindow("https://www.bilibili.com/", "登录 B 站");
            if (Window.GetWindow(this) is { IsVisible: true } owner) win.Owner = owner;
            win.Show();
            ToastWindow.Show("在内置窗口里登录 B 站", "登完关掉窗口，Cookie 会自动存下来", "", ToastKind.Info, 5000);
        }
        catch (Exception ex)
        {
            ToastWindow.Show("打开登录窗口失败", ex.Message, "", ToastKind.Error);
        }
    }

    private void BiliValidate_Click(object sender, RoutedEventArgs e)
    {
        var cookie = App.Current.Storage.Config.BiliCookie;
        if (string.IsNullOrWhiteSpace(cookie))
        {
            ToastWindow.Show("还没有 B 站 Cookie", "先点「自动提取」或「打开登录」", "", ToastKind.Info);
            return;
        }
        ToastWindow.Show("正在校验 B 站登录", "稍等", "", ToastKind.Info, 1800);
        _ = Task.Run(async () =>
        {
            var v = await BiliCookieExtractor.ValidateAsync(cookie);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ToastWindow.Show(v.Ok ? "B 站：" + v.Message : "B 站登录已失效", v.Message, "",
                    v.Ok ? ToastKind.Success : ToastKind.Error, 5000);
                RefreshBiliHint();
            }));
        });
    }

    /// <summary>切到设置里的某一类（左侧 9 个分类之一）。</summary>
    public void ShowSection(string? key)
    {
        var map = new (string Key, RadioButton Nav, FrameworkElement Panel)[]
        {
            ("general", SecGeneral, SecPanelGeneral),
            ("appearance", SecAppearance, SecPanelAppearance),
            ("play", SecPlay, SecPanelPlay),
            ("client", SecClient, SecPanelClient),
            ("account", SecAccount, SecPanelAccount),
            ("close", SecClose, SecPanelClose),
            ("schedule", SecSchedule, SecPanelSchedule),
            ("data", SecData, SecPanelData),
            ("about", SecAbout, SecPanelAbout)
        };
        if (map.Any(m => m.Panel is null)) return;
        var k = (key ?? "general").Trim().ToLowerInvariant();
        var hit = map.FirstOrDefault(m => m.Key == k);
        if (hit.Key is null) hit = map[0];

        _sectionLoading = true;
        try
        {
            foreach (var m in map)
            {
                var on = m.Key == hit.Key;
                m.Nav.IsChecked = on;
                m.Panel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        finally
        {
            _sectionLoading = false;
        }
    }

    private void Section_Checked(object sender, RoutedEventArgs e)
    {
        if (_sectionLoading || !IsInitialized) return;
        if ((sender as FrameworkElement)?.Tag is not string key) return;
        ShowSection(key);
    }

    private void LyricScale_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LyricScaleText is null) return;
        LyricScaleText.Text = (int)Math.Round(e.NewValue * 100) + "%";
        // 控件初始化时 Slider 会把 Value 从 0 夹到 Minimum 并触发一次，这里不能把它当成用户操作。
        if (_loading || !IsInitialized) return;
        App.Current.Storage.Config.LyricScale = Math.Round(e.NewValue, 2);
        Save();
        App.Current.Shell?.RefreshAll();
    }

    private void Vol_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VolValueText is null) return;
        VolValueText.Text = (int)Math.Round(e.NewValue * 100) + "%";
        if (_loading || !IsInitialized) return;
        var cfg = App.Current.Storage.Config;
        cfg.PlayerVolume = Math.Round(e.NewValue, 3);
        cfg.PlayerMuted = cfg.PlayerVolume <= 0.001;
        SwMuted.IsChecked = cfg.PlayerMuted;
        App.Current.BuiltinPlayer.Volume = cfg.PlayerMuted ? 0 : cfg.PlayerVolume;
        Save();
    }

    private void RefreshAccountHint()
    {
        if (AccountHint is null) return;
        var cookie = App.Current.Storage.Config.MusicCookie;
        if (string.IsNullOrWhiteSpace(cookie))
        {
            AccountHint.Text = "⚠ 还没有登录：点「自动提取」从本机网易云里取，或者扫码登录";
            AccountHint.Foreground = ThemeService.Brush("Warn");
        }
        else
        {
            AccountHint.Text = $"已保存登录信息（{cookie.Length} 字符）· 点「校验」确认它还有效";
            AccountHint.Foreground = ThemeService.Brush("TextFaint");
        }
    }

    private async void AutoCookie_Click(object sender, RoutedEventArgs e)
    {
        AccountHint.Text = "正在从本机网易云里找登录信息…";
        AccountHint.Foreground = ThemeService.Brush("TextFaint");
        var result = await Task.Run(() => NeteaseCookieExtractor.Extract());
        if (!result.Ok || string.IsNullOrWhiteSpace(result.Cookie))
        {
            AccountHint.Text = "⚠ 没取到：" + result.Message;
            AccountHint.Foreground = ThemeService.Brush("Warn");
            ToastWindow.Show("没取到 Cookie", result.Message, "可以改用扫码登录", ToastKind.Error);
            return;
        }

        var cfg = App.Current.Storage.Config;
        cfg.MusicCookie = result.Cookie;
        Save();
        CookieBox.Text = result.Cookie;
        AppLog.Info("手动提取 Cookie：" + result.Message);

        var (ok, message) = await NeteaseAuthService.ValidateAsync(result.Cookie);
        AccountHint.Text = ok ? "✓ " + message : "⚠ 取到了但校验不过：" + message;
        AccountHint.Foreground = ThemeService.Brush(ok ? "Success" : "Warn");
        ToastWindow.Show(ok ? "已登录网易云" : "Cookie 可能失效", message, result.Message, ok ? ToastKind.Success : ToastKind.Error);
        App.Current.Shell?.RefreshAll();
    }

    private async void ValidateCookie_Click(object sender, RoutedEventArgs e)
    {
        var cookie = CookieBox.Text.Trim();
        if (cookie.Length == 0)
        {
            RefreshAccountHint();
            return;
        }
        AccountHint.Text = "正在校验…";
        AccountHint.Foreground = ThemeService.Brush("TextFaint");
        var (ok, message) = await NeteaseAuthService.ValidateAsync(cookie);
        AccountHint.Text = (ok ? "✓ " : "⚠ ") + message;
        AccountHint.Foreground = ThemeService.Brush(ok ? "Success" : "Warn");
        if (ok)
        {
            App.Current.Storage.Config.MusicCookie = cookie;
            Save();
        }
    }

    private void QrLogin_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Dialogs.QrLoginWindow { Owner = Window.GetWindow(this) };
        var ok = dlg.ShowDialog() == true;
        SyncFromConfig();
        if (ok) ToastWindow.Show("登录成功", "内置播放器现在能放付费曲了", "", ToastKind.Success);
    }

    private void OpenFolder(string path)
    {
        try
        {
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ToastWindow.Show("打不开目录", ex.Message, "", ToastKind.Error);
        }
    }
}
