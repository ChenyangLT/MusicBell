using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace MusicBell.Core.Services;

/// <summary>
/// 从本机拿 B 站的登录 Cookie，给内置的 B 站播放器用。
/// 顺序固定：先 B 站客户端（哔哩哔哩桌面版，Chromium 内核），再 Edge / Chrome。
/// 解密方式跟网易云那套一样：v10 先试 DPAPI，再试 Local State 里的 AES-256-GCM 密钥。
/// </summary>
public static class BiliCookieExtractor
{
    public sealed record Result(bool Ok, string Message, string? Cookie, int Count, string? Source, bool FromClient)
    {
        public static Result Fail(string message) => new(false, message, null, 0, null, false);
    }

    /// <summary>要带进播放器的 Cookie，SESSDATA 最关键。</summary>
    private static readonly string[] Wanted =
    {
        "SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5",
        "buvid3", "buvid4", "b_nut", "sid", "bili_ticket"
    };

    /// <summary>按优先级列出本机所有可能存着 B 站 Cookie 的库：客户端 → Edge → Chrome。</summary>
    public static List<(string Name, string File, bool Client)> CandidateStores()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var list = new List<(string, string, bool)>();

        foreach (var root in new[]
                 {
                     Path.Combine(roaming, "bilibili"),
                     Path.Combine(roaming, "Bilibili"),
                     Path.Combine(local, "bilibili"),
                     Path.Combine(local, "Programs", "bilibili")
                 })
        {
            var file = Path.Combine(root, "Network", "Cookies");
            if (File.Exists(file)) list.Add(("B 站客户端", file, true));
        }

        void AddBrowser(string label, string userData)
        {
            try
            {
                if (!Directory.Exists(userData)) return;
                foreach (var dir in Directory.EnumerateDirectories(userData))
                {
                    var name = Path.GetFileName(dir);
                    if (!name.Equals("Default", StringComparison.OrdinalIgnoreCase) &&
                        !name.StartsWith("Profile", StringComparison.OrdinalIgnoreCase)) continue;
                    var file = Path.Combine(dir, "Network", "Cookies");
                    if (File.Exists(file)) list.Add((label + "（" + name + "）", file, false));
                }
            }
            catch { }
        }

        AddBrowser("Edge", Path.Combine(local, "Microsoft", "Edge", "User Data"));
        AddBrowser("Chrome", Path.Combine(local, "Google", "Chrome", "User Data"));

        return list;
    }

    public static Result Extract(string? preferFile = null)
    {
        var stores = CandidateStores();
        if (!string.IsNullOrWhiteSpace(preferFile) && File.Exists(preferFile))
        {
            var idx = stores.FindIndex(s => string.Equals(s.File, preferFile, StringComparison.OrdinalIgnoreCase));
            if (idx > 0)
            {
                var item = stores[idx];
                stores.RemoveAt(idx);
                stores.Insert(0, item);
            }
            else if (idx < 0)
            {
                stores.Insert(0, ("指定的库", preferFile!, false));
            }
        }

        if (stores.Count == 0)
            return Result.Fail("没找到 B 站客户端，也没找到 Edge / Chrome 的 Cookie 库");

        var messages = new List<string>();
        foreach (var store in stores)
        {
            var r = ExtractFrom(store.File);
            if (r is null) { messages.Add(store.Name + "：读不出来"); continue; }
            if (r.Value.Cookie is not null)
                return new Result(true, "已从 " + store.Name + " 取到 B 站登录 Cookie", r.Value.Cookie, r.Value.Count, store.Name, store.Client);
            messages.Add(store.Name + "：" + r.Value.Message);
        }

        return Result.Fail("都没取到 SESSDATA（" + string.Join("；", messages.Take(3)) + "）。可以先用那个客户端登录一次 B 站");
    }

    private static (string? Cookie, int Count, string Message)? ExtractFrom(string cookiesFile)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "mb-bili-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            // 浏览器在跑的时候库是被锁着的，先拷一份出来读
            File.Copy(cookiesFile, tmp, true);
            var aesKey = ReadAesKey(cookiesFile);
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var rows = 0;
            var encrypted = 0;
            var failed = 0;

            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = tmp,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT name,value,encrypted_value,expires_utc FROM cookies WHERE host_key LIKE '%bilibili.com%'";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.IsDBNull(0) ? "" : reader.GetString(0);
                if (string.IsNullOrWhiteSpace(name)) continue;
                rows++;
                var value = reader.IsDBNull(1) ? "" : reader.GetString(1);
                if (string.IsNullOrEmpty(value) && !reader.IsDBNull(2))
                {
                    encrypted++;
                    var blob = (byte[])reader.GetValue(2);
                    value = Decrypt(blob, aesKey) ?? "";
                    if (value.Length == 0) failed++;
                }
                if (!string.IsNullOrEmpty(value)) dict[name] = value;
            }

            if (!dict.TryGetValue("SESSDATA", out var sess) || string.IsNullOrWhiteSpace(sess))
                return (null, 0, failed > 0
                    ? $"有 {rows} 条 B 站 Cookie，其中 {failed} 条加密值解不开（浏览器可能开了应用绑定加密）"
                    : $"没有 SESSDATA（库里 {rows} 条 B 站 Cookie，看着是没登录过）");

            var parts = new List<string>();
            foreach (var name in Wanted)
                if (dict.TryGetValue(name, out var v) && !string.IsNullOrWhiteSpace(v))
                    parts.Add(name + "=" + v);
            // SESSDATA 必须排在最前面
            parts.Sort((a, b) => (a.StartsWith("SESSDATA=", StringComparison.Ordinal) ? 0 : 1)
                .CompareTo(b.StartsWith("SESSDATA=", StringComparison.Ordinal) ? 0 : 1));

            return (string.Join("; ", parts), parts.Count, "ok");
        }
        catch (Exception ex)
        {
            return (null, 0, ex.Message);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    private static byte[]? ReadAesKey(string cookiesFile)
    {
        try
        {
            var dir = Path.GetDirectoryName(cookiesFile);
            for (var i = 0; i < 3 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir))
            {
                var localState = Path.Combine(dir!, "Local State");
                if (!File.Exists(localState)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(localState));
                if (!doc.RootElement.TryGetProperty("os_crypt", out var crypt)) continue;
                if (!crypt.TryGetProperty("encrypted_key", out var keyEl)) continue;
                var raw = Convert.FromBase64String(keyEl.GetString() ?? "");
                var payload = raw.Length > 5 ? raw[5..] : raw;
                return ProtectedData.Unprotect(payload, null, DataProtectionScope.CurrentUser);
            }
        }
        catch (Exception ex) { AppLog.Warn("读取 B 站 Cookie 密钥失败：" + ex.Message); }
        return null;
    }

    private static string? Decrypt(byte[] blob, byte[]? aesKey)
    {
        if (blob.Length <= 3) return null;
        var prefix = Encoding.ASCII.GetString(blob, 0, 3);
        if (prefix is not ("v10" or "v11")) return null;   // v20 = 绑定应用的加密，解不了
        var payload = blob[3..];

        try
        {
            var plain = ProtectedData.Unprotect(payload, null, DataProtectionScope.CurrentUser);
            var text = Clean(plain);
            if (text is not null) return text;
        }
        catch { }

        if (aesKey is { Length: 32 } && payload.Length > 12 + 16)
        {
            try
            {
                var nonce = payload.AsSpan(0, 12);
                var cipher = payload.AsSpan(12, payload.Length - 12 - 16);
                var tag = payload.AsSpan(payload.Length - 16, 16);
                var plain = new byte[cipher.Length];
                using var gcm = new AesGcm(aesKey, 16);
                gcm.Decrypt(nonce, cipher, tag, plain);
                return Clean(plain);
            }
            catch { }
        }
        return null;
    }

    private static string? Clean(byte[] bytes)
    {
        if (bytes.Length == 0) return null;
        var text = Encoding.UTF8.GetString(bytes);
        if (Printable(text)) return text.TrimEnd('\0');
        if (bytes.Length > 32)
        {
            var tail = Encoding.UTF8.GetString(bytes, 32, bytes.Length - 32);
            if (Printable(tail)) return tail.TrimEnd('\0');
        }
        return null;
    }

    private static bool Printable(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        var good = s.Count(ch => ch >= 0x20 || ch == '\t');
        return good >= s.Length * 0.9;
    }

    // ── 校验 ───────────────────────────────────────────────────

    /// <summary>用 nav 接口确认 Cookie 还能用，顺便把昵称带回来。</summary>
    public static async Task<(bool Ok, string Message)> ValidateAsync(string? cookie, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cookie)) return (false, "还没取到 B 站 Cookie");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
            http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
            http.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", cookie);
            var json = await http.GetStringAsync("https://api.bilibili.com/x/web-interface/nav", ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var code = root.TryGetProperty("code", out var c) ? c.GetInt32() : -1;
            if (code != 0) return (false, "Cookie 失效了（code " + code + "）");
            if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty("isLogin", out var login) || !login.GetBoolean())
                return (false, "还没登录 B 站");
            var name = data.TryGetProperty("uname", out var u) ? u.GetString() : null;
            var vip = data.TryGetProperty("vipStatus", out var v) && v.GetInt32() == 1 ? "（大会员）" : "";
            return (true, "已登录：" + (name ?? "B 站用户") + vip);
        }
        catch (Exception ex)
        {
            return (false, "校验失败：" + ex.Message);
        }
    }
}