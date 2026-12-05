using System.Net;
using System.Text.Json;
using QRCoder;

namespace MusicBell.Core.Services;

/// <summary>
/// 网易云的登录：扫码（二维码 + 轮询）与 Cookie 校验。
/// 只做内置播放器需要的两件事：拿到 MUSIC_U，确认这个 Cookie 还有效。
/// </summary>
public sealed class NeteaseAuthService
{
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

    private const string Referer = "https://music.163.com/";

    private readonly CookieContainer _jar = new();
    private readonly HttpClient _http;

    public NeteaseAuthService()
    {
        var handler = new HttpClientHandler
        {
            CookieContainer = _jar,
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", Referer);
    }

    /// <summary>一个待扫的二维码。</summary>
    public sealed record QrSession(string Key, byte[] Png, string Content);

    /// <summary>扫码状态：800 过期 / 801 等扫码 / 802 已扫待确认 / 803 成功。</summary>
    public sealed record QrState(int Code, string Message, string? Cookie)
    {
        public bool Success => Code == 803 && !string.IsNullOrWhiteSpace(Cookie);
    }

    /// <summary>申请一个登录二维码。</summary>
    public async Task<QrSession?> CreateQrAsync(CancellationToken ct = default)
    {
        try
        {
            var json = await _http.GetStringAsync("https://music.163.com/api/login/qrcode/unikey?type=1", ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var code = root.TryGetProperty("code", out var c) ? c.GetInt32() : 0;
            if (code != 200) return null;
            if (!root.TryGetProperty("unikey", out var keyEl)) return null;
            var key = keyEl.GetString() ?? "";
            if (string.IsNullOrWhiteSpace(key)) return null;

            var content = "https://music.163.com/login?codekey=" + key;
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(8);
            return new QrSession(key, png, content);
        }
        catch (Exception ex)
        {
            AppLog.Warn("申请登录二维码失败：" + ex.Message);
            return null;
        }
    }

    /// <summary>查一次扫码结果，成功后返回可直接写进设置的 Cookie。</summary>
    public async Task<QrState> PollAsync(string key, CancellationToken ct = default)
    {
        try
        {
            var url = "https://music.163.com/api/login/qrcode/client/login?key=" + Uri.EscapeDataString(key) + "&type=1";
            using var res = await _http.GetAsync(url, ct).ConfigureAwait(false);
            var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var code = root.TryGetProperty("code", out var c) ? c.GetInt32() : 801;
            var message = root.TryGetProperty("message", out var m) ? (m.GetString() ?? "") : "";
            if (code == 803)
            {
                var cookie = BuildCookie();
                if (!string.IsNullOrWhiteSpace(cookie))
                    return new QrState(803, "登录成功", cookie);
                return new QrState(802, "已确认，但没拿到 Cookie，再等一会儿", null);
            }
            return new QrState(code, message, null);
        }
        catch (Exception ex)
        {
            AppLog.Warn("查询扫码结果失败：" + ex.Message);
            return new QrState(801, ex.Message, null);
        }
    }

    /// <summary>把 CookieContainer 里的登录态拼成一行 Cookie。</summary>
    public string? BuildCookie()
    {
        try
        {
            var cookies = _jar.GetCookies(new Uri("https://music.163.com"));
            var parts = new List<string>();
            foreach (var name in new[] { "MUSIC_U", "__csrf", "MUSIC_A", "NMTID" })
            {
                var c = cookies[name];
                if (c is not null && !string.IsNullOrWhiteSpace(c.Value))
                    parts.Add(name + "=" + c.Value);
            }
            return parts.Count == 0 ? null : string.Join("; ", parts);
        }
        catch { return null; }
    }

    /// <summary>校验一个 Cookie 还能不能用，返回昵称（拿不到昵称也算有效）。</summary>
    public static async Task<(bool Ok, string Message)> ValidateAsync(string? cookie, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cookie))
            return (false, "还没填 Cookie");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://music.163.com/api/nuser/account/get");
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            req.Headers.TryAddWithoutValidation("Referer", Referer);
            req.Headers.TryAddWithoutValidation("Cookie", cookie);
            using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
            var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var code = root.TryGetProperty("code", out var c) ? c.GetInt32() : 0;
            if (code != 200) return (false, "网易云说这个 Cookie 不行（code=" + code + "）");
            var nickname = "";
            if (root.TryGetProperty("profile", out var profile) && profile.ValueKind == JsonValueKind.Object &&
                profile.TryGetProperty("nickname", out var nick))
                nickname = nick.GetString() ?? "";
            return (true, string.IsNullOrWhiteSpace(nickname) ? "Cookie 有效" : "已登录：" + nickname);
        }
        catch (Exception ex)
        {
            return (false, "校验失败：" + ex.Message);
        }
    }
}
