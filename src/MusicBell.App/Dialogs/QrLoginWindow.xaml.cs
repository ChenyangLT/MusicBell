using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MusicBell.Core.Services;

namespace MusicBell.App.Dialogs;

/// <summary>扫码登录：生成二维码 → 每 1.5 秒问一次 → 成功后把 Cookie 存进设置。</summary>
public partial class QrLoginWindow : Window
{
    private readonly NeteaseAuthService _auth = new();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private string? _key;
    private bool _done;

    public QrLoginWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = StartAsync();
        _poll.Tick += (_, _) => _ = PollAsync();
        Closed += (_, _) => _poll.Stop();
    }

    private async System.Threading.Tasks.Task StartAsync()
    {
        _poll.Stop();
        _key = null;
        _done = false;
        QrHint.Text = "正在生成二维码…";
        QrHint.Visibility = Visibility.Visible;
        QrImage.Source = null;
        QrImage.Visibility = Visibility.Collapsed;
        StatusText.Text = "手机网易云音乐 → 左上角扫一扫";
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource("TextDim");
        RefreshBtn.IsEnabled = false;
        try
        {
            var session = await _auth.CreateQrAsync().ConfigureAwait(true);
            if (session is null)
            {
                QrHint.Text = "没生成出来";
                StatusText.Text = "网络不太好，点「换个码」再试一次";
                StatusText.Foreground = (System.Windows.Media.Brush)FindResource("Danger");
                RefreshBtn.IsEnabled = true;
                return;
            }
            _key = session.Key;
            var image = new BitmapImage();
            using (var stream = new MemoryStream(session.Png))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
            }
            image.Freeze();
            QrImage.Source = image;
            QrImage.Visibility = Visibility.Visible;
            QrHint.Visibility = Visibility.Collapsed;
            RefreshBtn.IsEnabled = true;
            _poll.Start();
        }
        catch (Exception ex)
        {
            AppLog.Warn("生成登录二维码失败：" + ex.Message);
            QrHint.Text = "出错了";
            StatusText.Text = ex.Message;
        }
    }

    private async System.Threading.Tasks.Task PollAsync()
    {
        if (_key is null || _done) return;
        try
        {
            var state = await _auth.PollAsync(_key).ConfigureAwait(true);
            if (state.Success && state.Cookie is not null)
            {
                _done = true;
                _poll.Stop();
                App.Current.Storage.Config.MusicCookie = state.Cookie;
                App.Current.Storage.SaveConfig();
                AppLog.Info("扫码登录成功，Cookie 已保存");
                var check = await NeteaseAuthService.ValidateAsync(state.Cookie).ConfigureAwait(true);
                App.Current.Shell?.SyncSettingsFromConfig();
                ToastWindow.Show("网易云登录成功", check.Ok ? check.Message : "已保存登录状态", "内置播放器现在能放会员曲了", ToastKind.Success);
                DialogResult = true;
                return;
            }
            StatusText.Text = state.Code switch
            {
                800 => "二维码过期了，点「换个码」",
                801 => "等你用手机扫一下…",
                802 => "扫到了，在手机上点一下确认",
                _ => state.Message
            };
            if (state.Code == 800) _poll.Stop();
        }
        catch (Exception ex)
        {
            AppLog.Warn("查询扫码结果失败：" + ex.Message);
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = StartAsync();

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        _poll.Stop();
        try { DialogResult = false; } catch (InvalidOperationException) { }
        Close();
    }

    private void Root_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close_Click(sender, e);
    }

    private void Head_Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
