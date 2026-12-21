using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicBell.App.Helpers;
using MusicBell.App.Services;
using MusicBell.Core.Models;
using MusicBell.Core.Services;

namespace MusicBell.App.Views;

public partial class PlayerView : UserControl
{
    private readonly List<TextBlock> _lines = new();
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(320) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly DispatcherTimer _scrollTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly NeteaseSearchClient _client = new();
    private CancellationTokenSource? _searchCts;
    private string _searchKeyword = "";
    private bool _dragging;
    private bool _muteBusy;
    private PlayerService? _player;
    private string? _externalTitle;
    private string? _externalSub;

    // 歌词滚动动画
    private double _scrollFrom;
    private double _scrollTo;
    private int _scrollTicks;
    private const int ScrollFrames = 16;

    public PlayerView()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        _refresh.Tick += (_, _) => UpdateStatus();
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            _ = RunSearchAsync(SearchBox.Text.Trim());
        };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            App.Current?.Storage.SaveConfig();
        };
        _scrollTimer.Tick += (_, _) => StepScroll();
        ThemeService.Changed += _ => Dispatcher.BeginInvoke(new Action(Render));
    }

    private void Attach()
    {
        var app = App.Current;
        if (app is null) return;
        _player = app.BuiltinPlayer;
        _player.Changed += OnChanged;
        _player.Tick += OnTick;
        _player.LyricMoved += OnLyricMoved;
        var cfg = app.Storage.Config;
        _player.Volume = cfg.PlayerMuted ? 0 : Math.Clamp(cfg.PlayerVolume, 0, 1);
        VolumeBar.Value = cfg.PlayerMuted ? 0 : Math.Clamp(cfg.PlayerVolume, 0, 1);
        ModeText.Text = "播放方式：" + PlaybackMethods.Name(cfg.PlaybackMethod) + "（设置 → 播放 里改）";
        _refresh.Start();
        Render();
        UpdateStatus();
        _ = UpdateLoginAsync();
    }

    private void Detach()
    {
        _refresh.Stop();
        _debounce.Stop();
        _scrollTimer.Stop();
        if (_player is null) return;
        _player.Changed -= OnChanged;
        _player.Tick -= OnTick;
        _player.LyricMoved -= OnLyricMoved;
        _player = null;
    }

    private void OnChanged() => Dispatcher.BeginInvoke(new Action(() => { Render(); UpdateStatus(); }));
    private void OnTick() => Dispatcher.BeginInvoke(new Action(UpdateStatus));
    private void OnLyricMoved() => Dispatcher.BeginInvoke(new Action(() => ScrollToCurrent()));

    /// <summary>外部（网易云客户端 / B 站）开始播放时，让播放页也如实显示正在放什么。</summary>
    public void ShowExternal(string title, string sub)
    {
        _externalTitle = title;
        _externalSub = sub;
        Render();
    }

    public void ClearExternal()
    {
        _externalTitle = null;
        _externalSub = null;
        Render();
    }

    public void Reload()
    {
        var cfg = App.Current.Storage.Config;
        ModeText.Text = "播放方式：" + PlaybackMethods.Name(cfg.PlaybackMethod) + "（设置 → 播放 里改）";
        if (cfg.PlayerMuted) VolumeBar.Value = 0;
        else VolumeBar.Value = Math.Clamp(cfg.PlayerVolume, 0, 1);
        Render();
        UpdateStatus();
    }

    private void Render()
    {
        var player = _player;
        if (player is null) return;
        var cfg = App.Current.Storage.Config;
        MuteBtn.Content = cfg.PlayerMuted ? "\uE74F" : "\uE767";
        VolText.Text = cfg.PlayerMuted ? "静音" : (int)Math.Round(cfg.PlayerVolume * 100) + "%";

        var track = player.Track;
        if (track is null)
        {
            TitleText.Text = _externalTitle ?? "还没有在放歌";
            SubText.Text = _externalSub ?? "在上面搜一首，或从日历点歌";
            CoverBox.Background = ThemeService.Brush("Card");
            CoverGlyph.Visibility = Visibility.Visible;
            PlayGlyph.Text = "\uE768";
            SeekBar.IsEnabled = false;
            BuildLyrics(null);
            return;
        }

        _externalTitle = null;
        _externalSub = null;
        TitleText.Text = track.Title;
        SubText.Text = !string.IsNullOrWhiteSpace(track.LocalPath)
            ? (string.IsNullOrWhiteSpace(track.Artist) ? "本地音频" : track.Artist + " · 本地音频")
            : string.IsNullOrWhiteSpace(track.Artist) ? "内置播放器" : track.Artist;
        CoverBox.Background = CoverService.ToBrush(player.Cover) ?? ThemeService.Brush("Card");
        CoverGlyph.Visibility = player.Cover is null ? Visibility.Visible : Visibility.Collapsed;
        PlayGlyph.Text = player.IsPlaying ? "\uE769" : "\uE768";
        SeekBar.IsEnabled = player.Duration > TimeSpan.Zero;
        if (player.LastError is { Length: > 0 } err)
        {
            ErrorText.Text = err + "（可以在设置里改成「走客户端」）";
            ErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            ErrorText.Visibility = Visibility.Collapsed;
        }
        if (!string.IsNullOrWhiteSpace(track.LocalPath)) BuildLyrics(null, local: true);
        else BuildLyrics(player.Lyrics);
    }

    private double LyricBase => Math.Round(14 * Math.Clamp(App.Current.Storage.Config.LyricScale, 1.0, 2.5), 1);

    private void BuildLyrics(NeteaseStreamClient.LrcDoc? doc, bool local = false)
    {
        LyricPanel.Children.Clear();
        _lines.Clear();
        _scrollTimer.Stop();
        var baseSize = LyricBase;
        var lineHeight = baseSize * 1.75;

        if (local)
        {
            LyricHint.Text = "本地音频";
            LyricPanel.Children.Add(new TextBlock
            {
                Text = "本地音频不联网，所以没有歌词",
                FontSize = Math.Max(13, baseSize * 0.62),
                Margin = new Thickness(0, 18, 0, 0),
                Foreground = ThemeService.Brush("TextFaint"),
            });
            return;
        }

        if (doc is null || !doc.HasLyrics)
        {
            LyricHint.Text = "没有歌词";
            LyricPanel.Children.Add(new TextBlock
            {
                Text = "网易云上这首歌还没有歌词",
                FontSize = Math.Max(13, baseSize * 0.62),
                Margin = new Thickness(0, 18, 0, 0),
                Foreground = ThemeService.Brush("TextFaint"),
            });
            return;
        }

        if (doc.Lines.Count == 0)
        {
            // 只有纯文本歌词：整段铺开，不跟时间走。
            LyricHint.Text = string.IsNullOrWhiteSpace(doc.Source) ? "纯文本歌词" : "纯文本歌词 · 取自 " + doc.Source;
            foreach (var text in doc.PlainLines)
            {
                LyricPanel.Children.Add(new TextBlock
                {
                    Text = text,
                    FontSize = baseSize,
                    LineHeight = lineHeight,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 4),
                    Foreground = ThemeService.Brush("TextDim"),
                    Opacity = ThemeService.IsLight ? 0.92 : 0.8,
                });
            }
            return;
        }

        LyricHint.Text = !string.IsNullOrWhiteSpace(doc.Source)
            ? "取自 " + doc.Source
            : doc.HasTranslation ? "原文 + 翻译" : "逐句滚动";
        foreach (var line in doc.Lines)
        {
            var tb = new TextBlock
            {
                Text = line.Text,
                FontSize = baseSize,
                LineHeight = lineHeight,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, baseSize * 0.22, 0, baseSize * 0.22),
                Foreground = ThemeService.Brush("TextFaint"),
                Opacity = ThemeService.IsLight ? 0.68 : 0.35,
            };
            LyricPanel.Children.Add(tb);
            _lines.Add(tb);
        }
        ScrollToCurrent(animate: false);
    }

    private void ScrollToCurrent(bool animate = true)
    {
        var player = _player;
        if (player is null) return;
        var idx = player.LyricIndex;
        var cfg = App.Current.Storage.Config;
        var baseSize = LyricBase;
        for (var i = 0; i < _lines.Count; i++)
        {
            var distance = idx < 0 ? 9 : Math.Abs(i - idx);
            var active = idx >= 0 && i == idx;
            _lines[i].Foreground = active
                ? ThemeService.Brush("Accent")
                : distance <= 2 ? ThemeService.Brush("Text") : ThemeService.Brush("TextDim");
            _lines[i].FontSize = active ? Math.Round(baseSize * 1.06, 1) : baseSize;
            _lines[i].FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            // 当前行最亮，越远越淡 —— 渐隐
            var falloff = distance switch { 1 => 0.65, 2 => 0.45, 3 => 0.32, _ => 0.22 };
            // 浅色背景上太淡会看不清，给个下限，仍然保留由近到远的渐隐。
            if (ThemeService.IsLight) falloff = Math.Max(falloff, 0.58);
            _lines[i].Opacity = active ? 1.0 : falloff;
        }

        if (idx < 0 || idx >= _lines.Count) return;
        var target = _lines[idx];
        double y;
        try
        {
            y = target.TransformToAncestor(LyricPanel).Transform(new Point(0, 0)).Y;
        }
        catch { return; }
        var view = LyricScroll.ViewportHeight;
        var want = Math.Max(0, y - view / 2 + target.ActualHeight / 2 + 10);
        if (!animate || Math.Abs(want - LyricScroll.VerticalOffset) < 4)
        {
            LyricScroll.ScrollToVerticalOffset(want);
            return;
        }
        StartScroll(want);
    }

    private void StartScroll(double target)
    {
        _scrollFrom = LyricScroll.VerticalOffset;
        _scrollTo = target;
        if (Math.Abs(_scrollTo - _scrollFrom) < 2) return;
        _scrollTicks = 0;
        _scrollTimer.Start();
    }

    private void StepScroll()
    {
        _scrollTicks++;
        var t = Math.Min(1.0, _scrollTicks / (double)ScrollFrames);
        var eased = 1 - Math.Pow(1 - t, 3);
        LyricScroll.ScrollToVerticalOffset(_scrollFrom + (_scrollTo - _scrollFrom) * eased);
        if (t >= 1.0) _scrollTimer.Stop();
    }

    private void UpdateStatus()
    {
        var player = _player;
        if (player is null) return;
        var pos = player.Position;
        var dur = player.Duration;
        PosText.Text = Clock(pos);
        DurText.Text = Clock(dur);
        if (!_dragging && dur > TimeSpan.Zero)
        {
            SeekBar.Value = Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0, 1);
        }
        PlayGlyph.Text = player.IsPlaying ? "\uE769" : "\uE768";
        var cfg = App.Current.Storage.Config;
        VolText.Text = cfg.PlayerMuted ? "静音" : (int)Math.Round(cfg.PlayerVolume * 100) + "%";
        MuteBtn.Content = cfg.PlayerMuted ? "\uE74F" : "\uE767";
    }

    private static string Clock(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes:00}:{span.Seconds:00}";
    }

    // ---------- 搜歌 ----------
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var text = SearchBox.Text.Trim();
        SearchHint.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _debounce.Stop();
        if (text.Length == 0)
        {
            HideResults();
            return;
        }
        _debounce.Start();
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        var text = SearchBox.Text.Trim();
        if (text.Length == 0) return;
        if (ResultList.Items.Count > 0 && ResultList.Items[0] is PlayerSongVm first)
        {
            PlaySong(first.Song);
            return;
        }
        _debounce.Stop();
        _ = RunSearchAsync(text);
    }

    private async System.Threading.Tasks.Task RunSearchAsync(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return;
        _searchKeyword = keyword;
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        try
        {
            var songs = await _client.SuggestAsync(keyword, 8, cts.Token).ConfigureAwait(true);
            if (cts.IsCancellationRequested) return;
            if (!string.Equals(_searchKeyword, keyword, StringComparison.Ordinal)) return;
            if (SearchBox.Text.Trim().Length == 0) return;

            var items = songs.Select(s => new PlayerSongVm(s)).ToList();
            ResultList.ItemsSource = items;
            ResultPanel.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (items.Count > 0) await FillCoversAsync(items).ConfigureAwait(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppLog.Warn("播放器搜索失败：" + ex.Message);
        }
    }

    private async System.Threading.Tasks.Task FillCoversAsync(List<PlayerSongVm> items)
    {
        var dir = App.Current.Storage.DataDir;
        foreach (var vm in items)
        {
            try
            {
                var image = await CoverService.GetAsync(vm.Song.Id, vm.Song.CoverUrl).ConfigureAwait(true);
                vm.SetCover(image);
            }
            catch { }
        }
        ResultList.Items.Refresh();
    }

    private void Result_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PlayerSongVm vm }) PlaySong(vm.Song);
    }

    private void PlaySong(NeteaseSong song)
    {
        HideResults();
        var label = string.IsNullOrWhiteSpace(song.Artist) ? song.Name : song.Artist + " " + song.Name;
        App.Current.PlayBuiltinSong(song.Id, song.Name, song.Artist ?? "", song.CoverUrl, label);
    }

    private void HideResults()
    {
        ResultPanel.Visibility = Visibility.Collapsed;
    }

    private void Root_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) HideResults();
    }

    // ---------- 登录 ----------
    private async System.Threading.Tasks.Task UpdateLoginAsync()
    {
        try
        {
            var cookie = App.Current.Storage.Config.MusicCookie;
            if (string.IsNullOrWhiteSpace(cookie))
            {
                LoginText.Text = "还没登录（只能试听）";
                return;
            }
            var check = await NeteaseAuthService.ValidateAsync(cookie).ConfigureAwait(true);
            LoginText.Text = check.Ok ? check.Message : "登录已失效";
            if (!check.Ok) AppLog.Info("内置播放器的 Cookie 校验：" + check.Message);
        }
        catch { LoginText.Text = "登录状态未知"; }
    }

    // ---------- 播放控制 ----------
    private void Play_Click(object sender, RoutedEventArgs e)
    {
        _player?.TogglePause();
        Render();
        UpdateStatus();
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        var player = _player;
        var track = player?.Track;
        if (player is null || track is null) return;
        player.Seek(TimeSpan.Zero);
        if (!player.IsPlaying) player.TogglePause();
        UpdateStatus();
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        _player?.Stop();
        Render();
        UpdateStatus();
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (_muteBusy) return;
        var cfg = App.Current.Storage.Config;
        var muted = !cfg.PlayerMuted;
        App.Current.SetMuted(muted);
        if (_player is not null)
            _player.Volume = muted ? 0 : Math.Clamp(cfg.PlayerVolume, 0, 1);
        if (muted) VolumeBar.Value = 0;
        else VolumeBar.Value = Math.Clamp(cfg.PlayerVolume, 0, 1);
        Render();
        UpdateStatus();
    }

    private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _muteBusy) return;
        var value = Math.Clamp(VolumeBar.Value, 0, 1);
        var cfg = App.Current.Storage.Config;
        cfg.PlayerVolume = value;
        if (value > 0.001 && cfg.PlayerMuted)
        {
            cfg.PlayerMuted = false;
            App.Current.SetMuted(false);
        }
        if (_player is not null) _player.Volume = cfg.PlayerMuted ? 0 : value;
        Render();
        UpdateStatus();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SeekBar_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e)
    {
        _dragging = true;
    }

    private void SeekBar_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        _dragging = false;
        var player = _player;
        if (player is null) return;
        player.SeekRatio(Math.Clamp(SeekBar.Value, 0, 1));
        UpdateStatus();
    }

    // ---------- 登录 ----------
    private void QrLogin_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Dialogs.QrLoginWindow { Owner = Window.GetWindow(this) };
        dialog.ShowDialog();
        var cfg = App.Current.Storage.Config;
        if (_player is not null) _player.Volume = cfg.PlayerMuted ? 0 : Math.Clamp(cfg.PlayerVolume, 0, 1);
        Render();
        _ = UpdateLoginAsync();
    }

    private void Account_Click(object sender, RoutedEventArgs e) => App.Current.Shell?.GoToSettings("account");

}
    // ---------- 搜索结果的行 ----------
    public sealed class PlayerSongVm
    {
        public PlayerSongVm(NeteaseSong song) => Song = song;

        public NeteaseSong Song { get; }
        public string Name => Song.Name;
        public string Subtitle => Song.Subtitle;
        public string DurationText => Song.DurationText;
        public ImageBrush? Cover { get; private set; }
        public Visibility CoverVis { get; private set; } = Visibility.Collapsed;
        public Visibility CoverFaintVis { get; private set; } = Visibility.Visible;

        public void SetCover(ImageSource src)
        {
            Cover = CoverService.ToBrush(src);
            CoverVis = Visibility.Visible;
            CoverFaintVis = Visibility.Collapsed;
        }
    }
