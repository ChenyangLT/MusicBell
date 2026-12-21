using System.IO;

namespace MusicBell.Core.Models;

/// <summary>本地音频 / 视频文件的识别与文件对话框过滤器。</summary>
public static class LocalMedia
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".ts"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".wma", ".m4a", ".aac", ".flac", ".ogg", ".opus"
    };

    /// <summary>WPF MediaElement / MediaPlayer 能直接播的扩展名集合（会随系统解码器略有差异）。</summary>
    public const string FileDialogFilter =
        "音频 / 视频|*.mp3;*.wav;*.wma;*.m4a;*.aac;*.flac;*.ogg;*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm|音频|*.mp3;*.wav;*.wma;*.m4a;*.aac;*.flac;*.ogg|视频|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm|所有文件|*.*";

    public static string Extension(string? path) => string.IsNullOrWhiteSpace(path) ? "" : Path.GetExtension(path);

    public static bool IsVideo(string? path) => VideoExtensions.Contains(Extension(path));

    public static bool IsAudio(string? path) => AudioExtensions.Contains(Extension(path));

    public static bool IsSupported(string? path) => IsVideo(path) || IsAudio(path);
}
