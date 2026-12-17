using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using MusicBell.App.Helpers;
using MusicBell.Core.Services;

namespace MusicBell.App.Views;

/// <summary>
/// 内置的 B 站播放器：一个 WebView2 装下视频页，不再去开用户的浏览器。
/// 登录信息按「B 站客户端 → Edge/Chrome → 本窗口」的顺序自动带上，
/// 在这个窗口里登录一次之后也会记下来，下次直接用。
/// </summary>
public partial class BiliPlayerWindow : Window
{
    private readonly string _url;
    private readonly string _label;
    private bool _initDone;
    private bool _closed;
    private bool _ending;
    private bool _immersive;
    private bool _minimizeHintShown;

    public BiliPlayerWindow(string url, string label)
    {
        InitializeComponent();
        _url = url;
        _label = string.IsNullOrWhiteSpace(label) ? "B 站视频" : label;
        TitleText.Text = _label;
        SubText.Text = "内置播放器 · 不占用浏览器";
        LoginBtn.Content = "登录";
        SourceInitialized += (_, _) => WindowFx.Apply(this, ThemeService.IsLight);
        Loaded += async (_, _) => await InitAsync();
        Closed += (_, _) => _closed = true;
        PreviewKeyDown += OnKey;
        StateChanged += (_, _) => UpdateChrome();
        ReloadLoginState();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // 点右上角 X / Alt+F4：按设置最小化，视频继续放，播完由自动关闭收尾。
        if (!_closed && App.Current.Storage.Config.MinimizeOnClose)
        {
            e.Cancel = true;
            MinimizeKeepPlaying();
            return;
        }
        // 关闭「X 时最小化」后，Alt+F4 / 系统关闭也要真的停下视频并清理 WebView。
        if (!_closed)
        {
            try
            {
                Web.CoreWebView2?.ExecuteScriptAsync(
                    "document.querySelectorAll('video').forEach(function(v){try{v.pause();}catch(e){}});");
            }
            catch { }
            _closed = true;
            AppLog.Info("B 站播放器已关闭");
            try { Web.Dispose(); } catch { }
        }
        base.OnClosing(e);
    }

    private void MinimizeKeepPlaying()
    {
        WindowState = WindowState.Minimized;
        if (_minimizeHintShown) return;
        _minimizeHintShown = true;
        AppLog.Info("B 站播放窗最小化，视频继续播放");
        App.Current.Dispatcher.BeginInvoke(new Action(() =>
            ToastWindow.Show("B 站播放窗已最小化", "视频继续播放，播完会自动关闭", "点任务栏里的 MusicBell 播放窗可以还原", ToastKind.Info)));
    }

    private static string DataDir() =>
        Path.Combine(App.Current.Storage.DataDir, "bili-webview");

    private async Task InitAsync()
    {
        try
        {
            // 关闭后台节流 / 窗口遮挡检测，并允许自动播放：最小化或被遮挡后也不会自动暂停。
            var options = new CoreWebView2EnvironmentOptions(
                "--autoplay-policy=no-user-gesture-required --disable-background-timer-throttling " +
                "--disable-backgrounding-occluded-windows --disable-renderer-backgrounding " +
                "--disable-features=CalculateNativeWinOcclusion");
            // 开发调试：设置 MUSICBELL_BILI_DEBUG_PORT=9222 可临时打开 WebView2 调试端口，用来验证自动恢复播放。
            var dbgPort = Environment.GetEnvironmentVariable("MUSICBELL_BILI_DEBUG_PORT");
            if (int.TryParse(dbgPort, out var port) && port is > 0 and < 65536)
                options.AdditionalBrowserArguments += $" --remote-debugging-port={port}";
            var env = await CoreWebView2Environment.CreateAsync(null, DataDir(), options);
            await Web.EnsureCoreWebView2Async(env);
            var core = Web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.IsSwipeNavigationEnabled = false;
            core.Settings.IsWebMessageEnabled = true;
            core.WebMessageReceived += OnWebMessage;

            core.NewWindowRequested += (_, e) =>
            {
                // 视频里点开别的页面，也留在同一个窗口里
                e.Handled = true;
                try { core.Navigate(e.Uri); } catch { }
            };
            core.NavigationCompleted += (_, _) =>
            {
                LoadingBox.Visibility = Visibility.Collapsed;
                _ = CaptureCookiesAsync();
                _ = AutoplayAsync();
                _ = StartGuardsAsync();
                _ = WatchEndedAsync();
            };
            core.NavigateToString(PlaceholderHtml());
            await Task.Delay(120);

            await InjectCookiesAsync(core);
            core.Navigate(_url);
            _initDone = true;
        }
        catch (Exception ex)
        {
            LoadingText.Text = "内置浏览器起不来：" + ex.Message;
            AppLog.Error("B 站内置播放器初始化失败", ex);
        }
    }

    private static string PlaceholderHtml() =>
        "<html><body style=\"margin:0;background:#0B0D12\"></body></html>";

    /// <summary>把 Cookie 塞进 WebView2，登录状态、清晰度都跟着来。</summary>
    private async Task InjectCookiesAsync(CoreWebView2 core)
    {
        var cookie = App.Current.Storage.Config.BiliCookie;
        if (string.IsNullOrWhiteSpace(cookie)) return;
        try
        {
            var manager = core.CookieManager;
            foreach (var pair in SplitCookie(cookie!))
            {
                manager.AddOrUpdateCookie(manager.CreateCookie(pair.Key, pair.Value, ".bilibili.com", "/"));
            }
        }
        catch (Exception ex) { AppLog.Warn("往 B 站播放器里写 Cookie 失败：" + ex.Message); }
        await Task.CompletedTask;
    }

    private static IEnumerable<KeyValuePair<string, string>> SplitCookie(string cookie)
    {
        foreach (var part in cookie.Split(';'))
        {
            var idx = part.IndexOf('=');
            if (idx <= 0) continue;
            var name = part[..idx].Trim();
            var value = part[(idx + 1)..].Trim();
            if (name.Length == 0 || value.Length == 0) continue;
            yield return new KeyValuePair<string, string>(name, value);
        }
    }

    /// <summary>登录之后把 Cookie 记下来，下次点歌直接带上。</summary>
    private async Task CaptureCookiesAsync()
    {
        var core = Web.CoreWebView2;
        if (core is null) return;
        try
        {
            var cookies = await core.CookieManager.GetCookiesAsync("https://www.bilibili.com");
            var wanted = new[] { "SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5", "buvid3", "buvid4", "b_nut" };
            var map = cookies
                .Where(c => wanted.Contains(c.Name, StringComparer.OrdinalIgnoreCase))
                .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
            if (!map.TryGetValue("SESSDATA", out var sess) || string.IsNullOrWhiteSpace(sess)) return;

            var cfg = App.Current.Storage.Config;
            var text = string.Join("; ", wanted.Where(map.ContainsKey).Select(n => n + "=" + map[n]));
            if (!string.Equals(cfg.BiliCookie, text, StringComparison.Ordinal))
            {
                cfg.BiliCookie = text;
                cfg.BiliCookieSource = "本应用（在这个窗口里登录的）";
                App.Current.Storage.SaveConfig();
                AppLog.Info("已记下 B 站登录状态（来自内置播放器）");
            }
            ReloadLoginState();
        }
        catch { }
    }

    /// <summary>
    /// 常驻守护脚本（直到窗口关闭）：
    /// 1) 压掉 B 站登录弹窗 / 打开 App 的提示层；
    /// 2) 把页面伪装成前台可见（B 站看到 hidden 会暂停）；
    /// 3) 不是用户自己点暂停的情况下，视频被页面脚本自动暂停就自动恢复播放。
    /// </summary>
    private async Task StartGuardsAsync()
    {
        var core = Web.CoreWebView2;
        if (core is null) return;
        const string js = @"(function(){
            try {
                var sels = ['.bili-mini-mask','.login-panel','.bili-login-card','[class*=""login-mask""]','[class*=""login-panel""]','.fixed-open-app','.launch-app-btn'];
                sels.forEach(function(s){ try{ document.querySelectorAll(s).forEach(function(e){ e.style.display='none'; }); }catch(e){} });
                try { document.documentElement.style.overflow='auto'; document.body.style.overflow='auto'; } catch(e){}
                try {
                    Object.defineProperty(document, 'hidden', { get: function(){ return false; }, configurable: true });
                    Object.defineProperty(document, 'visibilityState', { get: function(){ return 'visible'; }, configurable: true });
                } catch(e) {}
                var v = document.querySelector('video');
                if (!v) return 'novideo';
                if (!v.__mbGuarded) {
                    v.__mbGuarded = true;
                    v.addEventListener('play', function(){ window.__mbUserPaused = false; });
                    v.addEventListener('playing', function(){ window.__mbUserPaused = false; });
                    v.addEventListener('pause', function(){
                        if (!v.ended && !window.__mbUserPaused && Date.now() - (window.__mbUserAction || 0) > 1500) {
                            setTimeout(function(){
                                try { if (v.paused && !v.ended && !window.__mbUserPaused) { var p = v.play(); if (p && p.catch) p.catch(function(){}); window.__mbAutoResumeCount = (window.__mbAutoResumeCount || 0) + 1; } } catch(e) {}
                            }, 450);
                        }
                    });
                    if (!window.__mbDocGuard) {
                        window.__mbDocGuard = true;
                        document.addEventListener('pointerdown', function(ev){
                            try {
                                var t = ev.target;
                                if (t === v || (t && t.closest && t.closest('.bpx-player-video-area,.bpx-player-control-bottom,#bilibili-player,.bpx-player-container'))) {
                                    window.__mbUserAction = Date.now();
                                    setTimeout(function(){
                                        try { window.__mbUserPaused = v.paused && !v.ended; } catch(e) {}
                                    }, 360);
                                }
                            } catch(e) {}
                        }, true);
                    }
                }
                if (v.paused && !v.ended && !window.__mbUserPaused && Date.now() - (window.__mbUserAction || 0) > 1500) {
                    var p = v.play(); if (p && p.catch) p.catch(function(){});
                    return 'resume';
                }
                var cnt = window.__mbAutoResumeCount || 0;
                if (cnt > (window.__mbAutoResumeLogged || 0)) { window.__mbAutoResumeLogged = cnt; return 'resume'; }
                return v.paused ? 'user-paused' : 'playing';
            } catch(e) { return 'err'; }
        })();";
        while (!_closed)
        {
            try
            {
                var r = await core.ExecuteScriptAsync(js);
                if (r is not null && r.Contains("resume", StringComparison.Ordinal))
                    AppLog.Info("B 站视频被自动暂停，已自动恢复播放");
            }
            catch { }
            await Task.Delay(1200);
        }
    }

    /// <summary>盯着视频的 ended 事件：放完了就告诉 C#，好按设置延迟关窗。</summary>
    private async Task WatchEndedAsync()
    {
        var core = Web.CoreWebView2;
        if (core is null) return;
        const string js = @"(function(){
            function hook(){
                var v = document.querySelector('video');
                if (!v) { setTimeout(hook, 700); return; }
                if (v.getAttribute('data-mb-hook')) return;
                v.setAttribute('data-mb-hook', '1');
                v.addEventListener('ended', function(){
                    try { window.chrome.webview.postMessage('mb-ended'); } catch (e) {}
                });
            }
            hook();
            return 'ok';
        })();";
        for (var i = 0; i < 60; i++)
        {
            if (_closed) return;
            try { await core.ExecuteScriptAsync(js); } catch { }
            await Task.Delay(i < 10 ? 700 : 3000);
        }
    }

    private async void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string msg;
        try { msg = e.TryGetWebMessageAsString(); } catch { return; }
        if (msg != "mb-ended" || _ending) return;
        _ending = true;
        var cfg = App.Current.Storage.Config;
        if (!cfg.AutoCloseAfterPlay)
        {
            AppLog.Info("B 站视频放完了（没开「播完自动关闭」）");
            return;
        }
        var delay = Math.Clamp(cfg.AutoCloseDelaySeconds, 0, 120);
        AppLog.Info($"B 站视频放完了，{delay} 秒后关掉播放器");
        await Task.Delay(TimeSpan.FromSeconds(delay));
        if (!_closed) StopAndClose();
    }

    /// <summary>沉浸模式：隐藏自定义标题栏、换成底部工具条（只用于按需全屏）。</summary>
    public void SetImmersive(bool on)
    {
        _immersive = on;
        WindowState = on ? WindowState.Maximized : WindowState.Normal;
        UpdateChrome();
    }

    /// <summary>
    /// 全屏（最大化）时把标题栏换成底部 dock：退出 / 还原 / 关闭都在下面，一直亮着不自动隐藏。
    /// 标题栏和 dock 不叠在 WebView2 上面（叠会被视频挡住），而是各占一行。
    /// </summary>
    private void UpdateChrome()
    {
        var full = _immersive || WindowState == WindowState.Maximized;
        Bar.Visibility = full ? Visibility.Collapsed : Visibility.Visible;
        Dock.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        if (full && WindowState == WindowState.Normal) WindowState = WindowState.Maximized;
        else if (!full && WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
    }

    private void DockRestore_Click(object sender, RoutedEventArgs e) => ExitFullscreen();

    private void DockClose_Click(object sender, RoutedEventArgs e) => StopAndClose();

    private void ExitFullscreen()
    {
        _immersive = false;
        WindowState = WindowState.Normal;
        UpdateChrome();
    }

    private void ReloadLoginState()
    {
        var cfg = App.Current.Storage.Config;
        LoginBtn.Content = string.IsNullOrWhiteSpace(cfg.BiliCookie) ? "登录" : "已登录";
    }

    /// <summary>B 站的播放器加载完常常是暂停的，这里催它一下（不改设置，只点播放）。</summary>
    private async Task AutoplayAsync()
    {
        var core = Web.CoreWebView2;
        if (core is null) return;
        const string js = @"(function(){
            var v = document.querySelector('video');
            if (!v) return 'novideo';
            v.muted = false;
            v.volume = 1;
            if (v.paused && !window.__mbUserPaused) { var p = v.play(); if (p && p.catch) p.catch(function(){}); }
            return 'ok';
        })();";
        for (var i = 0; i < 14; i++)
        {
            if (_closed) return;
            try
            {
                var r = await core.ExecuteScriptAsync(js);
                if (r is not null && r.Contains("ok", StringComparison.Ordinal)) return;
            }
            catch { }
            await Task.Delay(800);
        }
    }

    private void Bar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Login_Click(object sender, RoutedEventArgs e)
    {
        try { Web.CoreWebView2?.Navigate("https://passport.bilibili.com/login"); } catch { }
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current.Storage.Config.MinimizeOnClose)
        {
            MinimizeKeepPlaying();
            return;
        }
        StopAndClose();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11) { ToggleFullscreen(); e.Handled = true; }
        else if (e.Key == Key.Escape) { StopAndClose(); e.Handled = true; }
    }

    private void ToggleFullscreen()
    {
        if (_immersive || WindowState == WindowState.Maximized) ExitFullscreen();
        else { _immersive = true; WindowState = WindowState.Maximized; UpdateChrome(); }
    }

    /// <summary>停下来并关窗（只停这个窗口里的视频，不碰用户的浏览器）。</summary>
    public void StopAndClose()
    {
        try
        {
            Web.CoreWebView2?.ExecuteScriptAsync(
                "document.querySelectorAll('video').forEach(function(v){try{v.pause();}catch(e){}});");
        }
        catch { }
        _closed = true;
        AppLog.Info("B 站播放器已关闭");
        try { Web.Dispose(); } catch { }
        Close();
    }
}
