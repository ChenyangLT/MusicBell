using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicBell.App.Helpers;
using MusicBell.Core.Models;
using MusicBell.Core.Services;

namespace MusicBell.App.Dialogs;

/// <summary>把一条排歌换成另一首歌，时间保持不动。</summary>
public partial class ReplaceSongWindow : Window
{
    private readonly NeteaseSearchClient _client = new();
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(320) };
    private readonly List<ReplaceVm> _rows = new();
    private ReplaceVm? _selected;
    private int _token;

    public ReplaceSongWindow(string? initialQuery = null)
    {
        InitializeComponent();
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await RunSearchAsync();
        };
        Loaded += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(initialQuery))
            {
                SearchBox.Text = initialQuery;
                SearchBox.CaretIndex = SearchBox.Text.Length;
            }
            SearchBox.Focus();
        };
        ResultList.ItemsSource = _rows;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) CloseSafe(false);
        };
    }

    /// <summary>用户选中的那首歌；取消时为 null。</summary>
    public NeteaseSong? Picked { get; private set; }

    private void Head_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var text = SearchBox.Text.Trim();
        if (text.Length == 0)
        {
            _debounce.Stop();
            _rows.Clear();
            ResultList.Items.Refresh();
            HintText.Text = "搜歌名，或写「歌手 歌名」；时间不变，只换歌";
            return;
        }
        _debounce.Stop();
        _debounce.Start();
    }

    private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        _debounce.Stop();
        if (_rows.Count > 0)
        {
            Pick(_rows[0]);
            return;
        }
        await RunSearchAsync();
        if (_rows.Count > 0) Pick(_rows[0]);
    }

    private async Task RunSearchAsync()
    {
        var keyword = SearchBox.Text.Trim();
        if (keyword.Length == 0) return;
        var token = ++_token;
        HintText.Text = "正在找…";
        IReadOnlyList<NeteaseSong> songs;
        try
        {
            songs = await _client.SuggestAsync(keyword, 10);
        }
        catch (Exception ex)
        {
            if (token == _token) HintText.Text = "搜不到：" + ex.Message;
            return;
        }
        if (token != _token) return;
        if (keyword != SearchBox.Text.Trim()) return;

        _rows.Clear();
        foreach (var s in songs) _rows.Add(new ReplaceVm(s));
        ResultList.Items.Refresh();
        HintText.Text = songs.Count == 0 ? "没搜到，换个关键词试试" : "点一首选中，双击直接换掉";
        await FillCoversAsync(_rows);
        _ = Dispatcher.BeginInvoke(new Action(() => ResultList.Items.Refresh()));
        // 默认就选中第一条：直接点「换成这首」也能用，不必先点一下结果。
        if (_rows.Count > 0) Pick(_rows[0]);
    }

    private async Task FillCoversAsync(List<ReplaceVm> rows)
    {
        foreach (var row in rows)
        {
            var src = await CoverService.GetAsync(row.Song.Id, row.Song.CoverUrl);
            if (src is null) continue;
            row.SetCover(src);
        }
    }

    private void Item_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ReplaceVm vm) return;
        Pick(vm);
        if (e.ClickCount >= 2) CloseSafe(true);
    }

    private void Pick(ReplaceVm vm)
    {
        _selected = vm;
        Picked = vm.Song;
        SaveBtn.IsEnabled = true;
        StatusText.Text = "将换成：" + vm.Song.Query;
        StatusText.Foreground = ThemeService.Brush("Accent");
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        Picked = _selected.Song;
        CloseSafe(true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => CloseSafe(false);

    private void CloseSafe(bool ok)
    {
        _debounce.Stop();
        try { DialogResult = ok; }
        catch (InvalidOperationException) { }
        Close();
    }
}

public sealed class ReplaceVm
{
    public ReplaceVm(NeteaseSong song) => Song = song;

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