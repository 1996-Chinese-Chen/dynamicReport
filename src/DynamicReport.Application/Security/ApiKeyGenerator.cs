using System.Security.Cryptography;
using System.Text;

namespace DynamicReport.Application.Security;

/// <summary>
/// API 密钥生成 / 哈希工具。
/// 格式：dr_ + 32 位十六进制随机串；库中只保存 SHA-256。
/// </summary>
public static class ApiKeyGenerator
{
    public const string Prefix = "dr_";

    public static (string Key, string Prefix, string Hash) Create()
    {
        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var key = Prefix + raw;
        return (key, key[..12], Hash(key));
    }

    public static string Hash(string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static bool LooksLikeKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.StartsWith(Prefix, StringComparison.Ordinal) && key.Length >= 20;
}
