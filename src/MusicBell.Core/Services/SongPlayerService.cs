using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MusicBell.Core.Models;

namespace MusicBell.Core.Services;

/// <summary>把「点歌」变成真的播起来：内置播放器 / 网易云客户端模拟点击 / B 站浏览器。</summary>
public sealed class SongPlayerService
{
    private readonly StorageService _storage;

    public SongPlayerService(StorageService storage) => _storage = storage;

    public AppConfig Config => _storage.Config;

    /// <summary>需要 App 打开内置播放器时触发。</summary>
    public event Action<PlayerTrack>? BuiltinPlayRequested;

    /// <summary>B 站视频播放请求（地址, 标题）：由 App 用内置的 WebView2 播放器打开，不再开浏览器。</summary>
    public event Action<string, string>? BiliPlayRequested;

    /// <summary>本地视频播放请求：由 App 用自带的视频窗播放。</summary>
    public event Action<SongEntry>? LocalVideoRequested;

    /// <summary>按排歌条目播放（带点歌人信息，记进历史）。</summary>
    public async Task<PlayResult> PlayAsync(SongEntry entry, Action<string>? log = null)
    {
        log ??= _ => { };
        var result = entry.Source == SongSources.Local
            ? PlayLocal(entry, log)
            : entry.Source == SongSources.Bili
                ? await PlayBiliAsync(entry.Url, entry.Title, log).ConfigureAwait(false)
                : await PlayNeteaseCoreAsync(entry.Title, entry.SongId, entry.DurationMs, log).ConfigureAwait(false);
        Record(entry.Display, entry.Source, result, entry.Requester);
        return result;
    }

    // ---------------- 本地文件 ----------------

    private PlayResult PlayLocal(SongEntry entry, Action<string> log)
    {
        var sw = Stopwatch.StartNew();
        var path = entry.Url;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return PlayResult.Fail(entry.Title, "本地文件不存在：" + path) with { Elapsed = sw.Elapsed };

        if (LocalMedia.IsVideo(path))
        {
            log("在内置播放器里打开本地视频：" + path);
            LocalVideoRequested?.Invoke(entry);
            sw.Stop();
            return PlayResult.Ok(entry.Title, PlayMethod.Local, "已打开本地视频") with { Elapsed = sw.Elapsed };
        }

        log("用内置播放器播放本地音频：" + path);
        BuiltinPlayRequested?.Invoke(new PlayerTrack(0, entry.Title, entry.Artist ?? "", entry.Title, null, path));
        sw.Stop();
        return PlayResult.Ok(entry.Title, PlayMethod.Builtin, "正在用内置播放器播放本地音频") with { Elapsed = sw.Elapsed };
    }

    /// <summary>按歌名播放（ClassIsland 行动、快速点歌、测试播放都走这里）。</summary>
    public async Task<PlayResult> PlayAsync(string query, string? songId = null, int durationMs = 0, Action<string>? log = null)
    {
        var result = await PlayNeteaseCoreAsync(query, songId, durationMs, log).ConfigureAwait(false);
        Record(query, SongSources.Netease, result, null);
        return result;
    }

    private void Record(string title, string source, PlayResult result, string? requester)
    {
        try
        {
            _storage.History.Add(new PlayRecord
            {
                At = DateTime.Now,
                Title = string.IsNullOrWhiteSpace(title) ? result.Query : title,
                Source = source,
                Method = result.Method.ToString(),
                Success = result.Success,
                Requester = requester
            });
        }
        catch (Exception ex) { AppLog.Warn("写入播放历史失败：" + ex.Message); }
    }

    // ---------------- B 站 ----------------

    private async Task<PlayResult> PlayBiliAsync(string? url, string query, Action<string>? log)
    {
        var sw = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(url))
        {
            var found = await new BiliSearchClient().SearchAsync(query, 1).ConfigureAwait(false);
            if (found.Count == 0) return PlayResult.Fail(query, "B 站没搜到这个视频");
            url = found[0].Url;
        }
        log("在内置的 B 站播放器里打开：" + url);
        BiliPlayRequested?.Invoke(url!, query);
        sw.Stop();
        return PlayResult.Ok(query, PlayMethod.Browser, "已在内置播放器里打开 B 站视频") with { Elapsed = sw.Elapsed };
    }

    // ---------------- 网易云 ----------------

    private async Task<PlayResult> PlayNeteaseCoreAsync(string query, string? songId, int durationMs, Action<string>? log)
    {
        var sw = Stopwatch.StartNew();
        query = (query ?? "").Trim();
        if (query.Length == 0 && string.IsNullOrEmpty(songId))
            return PlayResult.Fail(query, "没有歌名");

        log ??= _ => { };
        var method = Config.PlaybackMethod;
        long.TryParse(songId, out var id);
        if (id <= 0 && !string.IsNullOrWhiteSpace(songId) && long.TryParse(songId, out var parsed)) id = parsed;

        // 内置播放器
        if (!string.Equals(method, PlaybackMethods.Client, StringComparison.Ordinal))
        {
            if (id > 0)
            {
                var info = await NeteaseStreamClient.ResolveStreamAsync(id, Config.MusicCookie).ConfigureAwait(false);
                if (info.Ok)
                {
                    BuiltinPlayRequested?.Invoke(new PlayerTrack(id, query, "", query));
                    log("用内置播放器播放：" + query);
                    sw.Stop();
                    return PlayResult.Ok(query, PlayMethod.Builtin, "正在用内置播放器播放") with { Elapsed = sw.Elapsed };
                }
                log("内置播放器拿不到直链：" + info.Message);
                if (string.Equals(method, PlaybackMethods.Builtin, StringComparison.Ordinal))
                {
                    sw.Stop();
                    return PlayResult.Fail(query, info.Message) with { Elapsed = sw.Elapsed };
                }
            }
            else if (string.Equals(method, PlaybackMethods.Builtin, StringComparison.Ordinal))
            {
                return PlayResult.Fail(query, "内置播放器要先在联想列表里选一首具体的歌（缺歌曲 id）");
            }
        }

        // 播完自动关闭要用真实时长（条目里没记的话问一下接口）
        if (Config.AutoCloseAfterPlay || Config.CloseNetEaseAfterPlay)
            durationMs = await ResolveDurationAsync(songId, durationMs, log).ConfigureAwait(false);

        // 老路子：直接用协议
        if (!Config.PlayViaSearch)
        {
            var url = !string.IsNullOrEmpty(songId)
                ? "orpheus://song/" + songId
                : "orpheus://search?keyword=" + Uri.EscapeDataString(query);
            var okDirect = NetEaseAutomation.OpenUrl(url, log);
            if (okDirect) ScheduleCloseIfNeeded(durationMs);
            sw.Stop();
            return okDirect
                ? PlayResult.Ok(query, PlayMethod.DirectUrl, "已用链接唤起网易云") with { Elapsed = sw.Elapsed }
                : PlayResult.Fail(query, "唤起网易云失败") with { Elapsed = sw.Elapsed };
        }

        // 客户端模拟点击（自定义步骤）
        var exe = Config.NetEasePathResolved;
        var hwnd = await NetEaseAutomation.EnsureWindowAsync(exe, 25000, log).ConfigureAwait(false);
        if (hwnd == IntPtr.Zero)
            return PlayResult.Fail(query, "没找到网易云窗口，也没能启动它");

        var steps = Config.ClientSteps is { Count: > 0 } custom ? custom : DefaultPlaySteps.Create(Config);
        var options = new PlayStepEngine.Options
        {
            Query = query,
            Label = query,
            KeyDelayMs = Math.Clamp(Config.KeyDelayMs, 30, 2000),
            RestoreClipboard = Config.RestoreClipboard,
            AutoPlayFirst = Config.AutoPlayFirst,
            OpenNowPlaying = Config.OpenNowPlaying,
            BringToFront = Config.BringNetEaseToFront,
            ClickOffsetX = Config.ClickOffsetX,
            ClickOffsetY = Config.ClickOffsetY,
            Log = log
        };

        var result = await PlayStepEngine.RunAsync(steps, options).ConfigureAwait(false);
        if (result.Success) ScheduleCloseIfNeeded(durationMs);
        return result with { Elapsed = sw.Elapsed };
    }

    /// <summary>不知道时长时问一下歌曲详情接口。</summary>
    private static async Task<int> ResolveDurationAsync(string? songId, int durationMs, Action<string> log)
    {
        if (durationMs > 5000) return durationMs;
        if (!long.TryParse(songId, out var id) || id <= 0) return durationMs;
        try
        {
            var songs = await new NeteaseSearchClient().DetailsAsync(new[] { id }).ConfigureAwait(false);
            var d = songs.FirstOrDefault();
            if (d is not null && d.DurationMs > 5000)
            {
                log($"查到歌曲时长：{d.DurationMs / 1000.0:F0} 秒");
                return d.DurationMs;
            }
        }
        catch (Exception ex) { AppLog.Warn("查歌曲时长失败：" + ex.Message); }
        return durationMs;
    }

    /// <summary>播完（时长 + 设置的延迟秒数）后关闭网易云。</summary>
    private void ScheduleCloseIfNeeded(int durationMs)
    {
        if (!Config.AutoCloseAfterPlay && !Config.CloseNetEaseAfterPlay) return;
        var ms = durationMs > 5000 ? durationMs : 240_000;
        var extra = Math.Clamp(Config.AutoCloseDelaySeconds, 0, 120);
        var delay = TimeSpan.FromMilliseconds(ms + extra * 1000);
        AppLog.Info($"将在 {delay.TotalMinutes:F1} 分钟后关闭网易云（时长 {(ms > 5000 ? (ms / 1000.0).ToString("F0") : "未知")} 秒 + 延迟 {extra} 秒）");
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay).ConfigureAwait(false);
                NetEaseAutomation.CloseNetEase();
            }
            catch (Exception ex) { AppLog.Warn("自动关闭网易云失败：" + ex.Message); }
        });
    }
}
