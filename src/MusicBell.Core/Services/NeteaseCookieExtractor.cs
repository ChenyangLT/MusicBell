using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace MusicBell.Core.Services;

/// <summary>
/// 从本机网易云客户端（CEF）的 Cookies 库里把登录 Cookie 抠出来，直接给内置播放器用。
/// 解密先试老式 DPAPI（v10 + DPAPI 整段），再试 Chrome 新版 AES-GCM（key 在 Local State 里，同样用 DPAPI 包着）。
/// </summary>
public static class NeteaseCookieExtractor
{
    public sealed record Result(bool Ok, string Message, string? Cookie, int Count, string? FilePath)
    {
        public static Result Fail(string message) => new(false, message, null, 0, null);
    }

    /// <summary>本机可能放网易云数据的几个根目录。</summary>
    public static IReadOnlyList<string> Roots()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new[]
        {
            Path.Combine(local, "NetEase", "CloudMusic"),
            Path.Combine(local, "Netease", "CloudMusic"),
            Path.Combine(roaming, "NetEase", "CloudMusic"),
            Path.Combine(roaming, "Netease", "CloudMusic")
        }.Where(Directory.Exists).ToList();
    }

    /// <summary>找所有可能的 Cookies 数据库（CEF 一般在 webappXXXX 目录下）。</summary>
    public static List<string> CandidateFiles()
    {
        var list = new List<string>();
        foreach (var root in Roots())
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "Cookies", SearchOption.AllDirectories))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Length is > 4096 and < 32 * 1024 * 1024) list.Add(file);
                    }
                    catch { }
                }
            }
            catch { }
        }
        return list;
    }

    public static Result Extract(string? preferFile = null)
    {
        // 1) 先扫明文：网易云会把整段 Cookie 写进广告统计库里，比解密 CEF 库靠谱得多
        var plain = TryPlaintext();
        if (plain.Ok) return plain;

        // 2) 退回 CEF 的 Cookies 数据库（DPAPI / AES-GCM）
        var files = CandidateFiles();
        if (!string.IsNullOrWhiteSpace(preferFile) && File.Exists(preferFile))
        {
            files.RemoveAll(f => string.Equals(f, preferFile, StringComparison.OrdinalIgnoreCase));
            files.Insert(0, preferFile!);
        }
        if (files.Count == 0)
            return Result.Fail(plain.Message + "；也没找到网易云客户端的 Cookies 数据库（先在网易云里登录一次试试）");

        var messages = new List<string>();
        foreach (var file in files)
        {
            var r = ExtractFrom(file);
            if (r.Ok) return r;
            messages.Add(Path.GetFileName(Path.GetDirectoryName(file)) + "：" + r.Message);
        }
        return Result.Fail(plain.Message + "；找到 Cookies 数据库但解不开（" + string.Join("；", messages.Take(2)) + "）");
    }

    private static Result ExtractFrom(string cookiesFile)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "mb-cookies-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            File.Copy(cookiesFile, tmp, true);
            var aesKey = ReadAesKey(cookiesFile);
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = tmp,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT host_key,name,value,encrypted_value FROM cookies WHERE host_key LIKE '%163.com%'";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.IsDBNull(1) ? "" : reader.GetString(1);
                if (string.IsNullOrWhiteSpace(name)) continue;
                var value = reader.IsDBNull(2) ? "" : reader.GetString(2);
                if (string.IsNullOrEmpty(value) && !reader.IsDBNull(3))
                {
                    var blob = (byte[])reader.GetValue(3);
                    value = Decrypt(blob, aesKey) ?? "";
                }
                if (!string.IsNullOrEmpty(value)) dict[name] = value;
            }

            if (!dict.TryGetValue("MUSIC_U", out var musicU) || string.IsNullOrWhiteSpace(musicU))
                return Result.Fail("没有 MUSIC_U（多半是还没在客户端里登录）");

            // MUSIC_U 放最前面，其余常用的跟上
            var parts = new List<string> { "MUSIC_U=" + musicU };
            foreach (var name in new[] { "__csrf", "MUSIC_A", "NMTID", "os", "appver", "_ntes_nuid" })
                if (dict.TryGetValue(name, out var v) && !string.IsNullOrWhiteSpace(v))
                    parts.Add(name + "=" + v);

            return new Result(true, "已取到登录 Cookie", string.Join("; ", parts), parts.Count, cookiesFile);
        }
        catch (Exception ex)
        {
            return Result.Fail(ex.Message);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    /// <summary>Chrome/CEF 的 Local State 里存着 AES 密钥（外面套一层 DPAPI）。</summary>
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
                // 前面 5 个字节是 "DPAPI"
                var payload = raw.Length > 5 ? raw[5..] : raw;
                return ProtectedData.Unprotect(payload, null, DataProtectionScope.CurrentUser);
            }
        }
        catch (Exception ex) { AppLog.Warn("读取 CEF 密钥失败：" + ex.Message); }
        return null;
    }

    private static string? Decrypt(byte[] blob, byte[]? aesKey)
    {
        if (blob.Length <= 3) return null;
        var prefix = Encoding.ASCII.GetString(blob, 0, 3);
        if (prefix is not ("v10" or "v11")) return null;
        var payload = blob[3..];

        // 老式：整段就是 DPAPI
        try
        {
            var plain = ProtectedData.Unprotect(payload, null, DataProtectionScope.CurrentUser);
            var text = Clean(plain);
            if (text is not null) return text;
        }
        catch { }

        // 新版：AES-256-GCM（12 字节 nonce + 密文 + 16 字节 tag）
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

        // 有些版本前面带 32 字节的域哈希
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

    // ── 明文扫描 ────────────────────────────────────────────────
    // 网易云客户端会把整段请求头 Cookie（含 MUSIC_U）以明文存进广告/统计数据库，
    // 这条路不依赖 DPAPI 也不依赖 CEF 密钥，实测可行。

    private static readonly string[] WantedKeys =
    {
        "MUSIC_U", "__csrf", "MUSIC_A", "NMTID", "clientSign", "appver", "os", "WNMCID", "deviceId"
    };

    private static Result TryPlaintext()
    {
        var hits = new List<(string File, string Cookie)>();
        foreach (var file in PlainCandidates())
        {
            try
            {
                var text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
                var idx = text.IndexOf("MUSIC_U=", StringComparison.Ordinal);
                if (idx < 0) continue;
                var start = Math.Max(0, idx - 3000);
                var end = Math.Min(text.Length, idx + 3000);
                var window = text.Substring(start, end - start);
                var cookie = PickCookie(window);
                if (cookie is not null) hits.Add((file, cookie));
            }
            catch { }
        }
        if (hits.Count == 0) return Result.Fail("没在网易云的数据目录里找到明文登录信息");
        // 广告统计库里那份通常是最新的整段 Cookie
        var best = hits.OrderByDescending(h => h.File.Contains("APMStorage", StringComparison.OrdinalIgnoreCase))
                       .ThenByDescending(h => h.Cookie.Length)
                       .First();
        var count = best.Cookie.Split(';').Length;
        return new Result(true, "已从网易云本地数据里取到登录 Cookie", best.Cookie, count, best.File);
    }

    private static IEnumerable<string> PlainCandidates()
    {
        var list = new List<string>();
        foreach (var root in Roots())
        {
            try
            {
                foreach (var pattern in new[] { "*.db", "*.json", "*.txt", "*.log" })
                {
                    foreach (var file in Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories))
                    {
                        try
                        {
                            var len = new FileInfo(file).Length;
                            if (len is > 2048 and < 80 * 1024 * 1024) list.Add(file);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }
        return list
            .OrderByDescending(f => f.Contains("APMStorage", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(f => f.Contains("webapp", StringComparison.OrdinalIgnoreCase))
            .Take(80);
    }

    private static string? PickCookie(string window)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in WantedKeys)
        {
            var m = Regex.Match(window, "(?:^|[;&?])\\s*" + Regex.Escape(name) + "=([A-Za-z0-9%._~+/=-]{4,8192})");
            if (!m.Success) continue;
            var value = Uri.UnescapeDataString(m.Groups[1].Value);
            if (!string.IsNullOrWhiteSpace(value)) dict[name] = value;
        }
        if (!dict.TryGetValue("MUSIC_U", out var musicU) || musicU.Length < 32) return null;

        var parts = new List<string> { "MUSIC_U=" + musicU };
        foreach (var name in new[] { "__csrf", "MUSIC_A", "NMTID", "clientSign", "appver", "os", "WNMCID", "deviceId" })
            if (dict.TryGetValue(name, out var v)) parts.Add(name + "=" + v);
        return string.Join("; ", parts);
    }
}
