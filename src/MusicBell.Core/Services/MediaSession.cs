namespace MusicBell.Core.Services;

/// <summary>
/// 记一下「哪些东西是本软件打开的」。上课收尾、退出收尾时只关自己开的，
/// 用户自己点开的网易云 / 自己开的 B 站页面一律不碰。
/// </summary>
public static class MediaSession
{
    private static readonly object Gate = new();

    /// <summary>网易云是不是这次由本软件拉起来的。</summary>
    public static bool NeteaseStartedByUs { get; private set; }
    public static DateTime? NeteaseStartedAt { get; private set; }

    /// <summary>B 站页面是不是本软件打开的（登记在 bili-tabs.json 里的那些）。</summary>
    public static bool BiliOpenedByUs { get; private set; }
    public static DateTime? BiliOpenedAt { get; private set; }
    public static string? LastBiliHint { get; private set; }

    public static void MarkNeteaseStarted()
    {
        lock (Gate)
        {
            NeteaseStartedByUs = true;
            NeteaseStartedAt = DateTime.Now;
        }
    }

    public static void MarkNeteaseClosed()
    {
        lock (Gate)
        {
            NeteaseStartedByUs = false;
            NeteaseStartedAt = null;
        }
    }

    public static void MarkBiliOpened(string? hint)
    {
        lock (Gate)
        {
            BiliOpenedByUs = true;
            BiliOpenedAt = DateTime.Now;
            if (!string.IsNullOrWhiteSpace(hint)) LastBiliHint = hint;
        }
    }

    public static void MarkBiliClosed()
    {
        lock (Gate)
        {
            BiliOpenedByUs = false;
            BiliOpenedAt = null;
            LastBiliHint = null;
        }
    }

    public static void Reset()
    {
        lock (Gate)
        {
            NeteaseStartedByUs = false;
            NeteaseStartedAt = null;
            BiliOpenedByUs = false;
            BiliOpenedAt = null;
            LastBiliHint = null;
        }
    }
}
