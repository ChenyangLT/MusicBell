using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using MusicBell.Core.Services;

namespace MusicBell.App.Views;

/// <summary>本地视频播放窗：自带 MediaElement、暂停/重播/全屏，点 X 默认最小化继续播放，放完按设置自动关闭。</summary>
public partial class LocalVideoWindow : Window
{
    private readonly string _path;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _closed;
    private bool _fullscreen;
    private bool _playing;
    private bool _minHintShown;
    private WindowState _restoreState = WindowState.Normal;
    private double _restoreW = 1024, _restoreH = 640;

    public LocalVideoWindow(string path, string title)
    {
        InitializeComponent();
        _path = path;
        TitleText.Text = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(path) : title;
        _timer.Tick += (_, _) => UpdateTime();
        Loaded += OnLoaded;
        Closed += (_, _) => _timer.Stop();
        KeyDown += OnKeyDown;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(_path))
            {
                ShowError("本地文件不存在：" + _path);
                return;
            }
            Video.Volume = Math.Clamp(App.Current.Storage.Config.PlayerVolume, 0, 1);
            Video.Source = new Uri(_path, UriKind.Absolute);
            Video.Play();
            _playing = true;
            PlayPauseBtn.Content = "\uE769";
            _timer.Start();
        }
        catch (Exception ex)
        {
            ShowError("打开本地视频失败：" + ex.Message);
        }
    }

    private void Video_MediaOpened(object sender, RoutedEventArgs e)
    {
        UpdateTime();
        StatusText.Text = "本地视频";
    }

    private void Video_MediaEnded(object sender, RoutedEventArgs e)
    {
        _playing = false;
        PlayPauseBtn.Content = "\uE768";
        StatusText.Text = "已放完";
        UpdateTime();
        var cfg = App.Current.Storage.Config;
        AppLog.Info("本地视频放完了");
        if (!cfg.AutoCloseAfterPlay) return;
        var delay = Math.Clamp(cfg.AutoCloseDelaySeconds, 0, 120);
        AppLog.Info($"本地视频放完了，{delay} 秒后关掉播放器");
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delay)).ConfigureAwait(false);
                await Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_closed && !_playing) StopAndClose();
                }));
            }
            catch (Exception ex) { AppLog.Warn("本地视频收尾失败：" + ex.Message); }
        });
    }

    private void Video_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        ShowError("这个视频放不了（系统缺少对应解码器）：" + (e.ErrorException?.Message ?? "未知错误"));
        AppLog.Warn("本地视频播放失败：" + (e.ErrorException?.Message ?? "unknown"));
    }

    private void ShowError(string message)
    {
        _playing = false;
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
        StatusText.Text = "播放失败";
    }

    private void UpdateTime()
    {
        var pos = Video.Position;
        var hasDur = Video.NaturalDuration.HasTimeSpan;
        var dur = hasDur ? Video.NaturalDuration.TimeSpan : TimeSpan.Zero;
        TimeText.Text = $"{Format(pos)} / {(hasDur ? Format(dur) : "--:--")}";
    }

    private static string Format(TimeSpan t)
    {
        var total = (int)Math.Floor(Math.Max(0, t.TotalSeconds));
        var h = total / 3600;
        var m = (total % 3600) / 60;
        var s = total % 60;
        return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m.ToString("00") + ":" + s.ToString("00");
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (Video.Source is null) return;
        if (Video.NaturalDuration.HasTimeSpan && Video.Position >= Video.NaturalDuration.TimeSpan)
        {
            Video.Position = TimeSpan.Zero;
            Video.Play();
            _playing = true;
            PlayPauseBtn.Content = "\uE769";
            StatusText.Text = "本地视频";
            return;
        }
        if (_playing)
        {
            Video.Pause();
            _playing = false;
            PlayPauseBtn.Content = "\uE768";
        }
        else
        {
            Video.Play();
            _playing = true;
            PlayPauseBtn.Content = "\uE769";
        }
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (Video.Source is null) return;
        Video.Position = TimeSpan.Zero;
        Video.Play();
        _playing = true;
        PlayPauseBtn.Content = "\uE769";
        StatusText.Text = "本地视频";
    }

    private void FullBtn_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void Video_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) ToggleFullscreen();
        else PlayPause_Click(sender, e);
    }

    private void ToggleFullscreen()
    {
        if (!_fullscreen)
        {
            _restoreState = WindowState;
            _restoreW = Width;
            _restoreH = Height;
            if (WindowState == WindowState.Normal)
            {
                _restoreW = ActualWidth > 0 ? ActualWidth : Width;
                _restoreH = ActualHeight > 0 ? ActualHeight : Height;
            }
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            Topmost = true;
            _fullscreen = true;
            FullBtn.Content = "退出全屏";
        }
        else
        {
            Topmost = false;
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanResize;
            Width = _restoreW;
            Height = _restoreH;
            if (_restoreState == WindowState.Maximized) WindowState = WindowState.Maximized;
            _fullscreen = false;
            FullBtn.Content = "全屏";
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _fullscreen) { ToggleFullscreen(); e.Handled = true; }
        else if (e.Key == Key.F11) { ToggleFullscreen(); e.Handled = true; }
        else if (e.Key == Key.Space) { PlayPause_Click(sender, e); e.Handled = true; }
    }

    private void Bar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { ToggleFullscreen(); return; }
        if (e.ButtonState == MouseButtonState.Pressed && !_fullscreen)
        {
            try { DragMove(); } catch { }
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void DockClose_Click(object sender, RoutedEventArgs e) => StopAndClose();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closed && App.Current.Storage.Config.MinimizeOnClose)
        {
            e.Cancel = true;
            MinimizeKeepPlaying();
            return;
        }
        if (!_closed)
        {
            _closed = true;
            try { Video.Stop(); Video.Close(); } catch { }
            AppLog.Info("本地视频播放器已关闭");
        }
        base.OnClosing(e);
    }

    private void MinimizeKeepPlaying()
    {
        if (_fullscreen) ToggleFullscreen();
        WindowState = WindowState.Minimized;
        if (!_minHintShown)
        {
            _minHintShown = true;
            AppLog.Info("本地视频播放窗最小化，视频继续播放");
            if (App.Current.Storage.Config.ShowNotification)
                ToastWindow.Show("本地视频已最小化", "视频继续播放，播完会自动关闭", "点任务栏里的播放窗可以还原", ToastKind.Info);
        }
    }

    /// <summary>明确关闭：停掉视频并关窗（不会触发最小化）。</summary>
    public void StopAndClose()
    {
        if (_closed) return;
        _closed = true;
        try { Video.Stop(); Video.Close(); } catch { }
        AppLog.Info("本地视频播放器已关闭");
        try { Close(); } catch { }
    }
}