using System;
using System.Security.Cryptography;
using System.Text;

namespace MusicBell.App.Helpers;

/// <summary>设置页密码保护：只存 PBKDF2-SHA256 的加盐哈希，不存明文。</summary>
public static class PasswordLock
{
    private const int Iterations = 100_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public static bool IsEnabled => !string.IsNullOrWhiteSpace(App.Current.Storage.Config.SettingsPasswordHash);

    public static bool Verify(string? password)
    {
        var stored = App.Current.Storage.Config.SettingsPasswordHash;
        if (string.IsNullOrWhiteSpace(stored)) return true;
        if (password is null) return false;
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2") return false;
        if (!int.TryParse(parts[1], out var iter) || iter < 10_000) return false;
        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iter, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch { return false; }
    }

    public static void Set(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        var cfg = App.Current.Storage.Config;
        cfg.SettingsPasswordHash = $"pbkdf2${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
        App.Current.Storage.SaveConfig();
    }

    public static void Clear()
    {
        App.Current.Storage.Config.SettingsPasswordHash = null;
        App.Current.Storage.SaveConfig();
    }
}