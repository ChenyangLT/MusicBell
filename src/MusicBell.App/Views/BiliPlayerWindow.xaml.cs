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

    private static string DataDir() =>
        Path.Combine(App.Current.Storage.DataDir, "bili-webview");

    private async Task InitAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, DataDir());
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
                _ = SuppressLoginAsync();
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

    /// <summary>B 站没登录时总会弹一个盖住页面的登录框，这里持续把它按下去。</summary>
    private async Task SuppressLoginAsync()
    {
        var core = Web.CoreWebView2;
        if (core is null) return;
        const string js = @"(function(){
            var sels = ['.bili-mini-mask','.login-panel','.bili-login-card','[class*=""login-mask""]','[class*=""login-panel""]','.fixed-open-app','.launch-app-btn'];
            sels.forEach(function(s){ try{ document.querySelectorAll(s).forEach(function(e){ e.style.display='none'; }); }catch(e){} });
            try { document.documentElement.style.overflow='auto'; document.body.style.overflow='auto'; } catch(e){}
            return 'ok';
        })();";
        for (var i = 0; i < 240; i++)
        {
            if (_closed) return;
            try { await core.ExecuteScriptAsync(js); } catch { }
            await Task.Delay(800);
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
            if (v.paused) { var p = v.play(); if (p && p.catch) p.catch(function(){}); }
            return 'ok';
        })();";
        for (var i = 0; i < 8; i++)
        {
            if (_closed) return;
            try
            {
                var r = await core.ExecuteScriptAsync(js);
                if (r is not null && r.Contains("ok", StringComparison.Ordinal)) return;
            }
            catch { }
            await Task.Delay(900);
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

    private void Close_Click(object sender, RoutedEventArgs e) => StopAndClose();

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