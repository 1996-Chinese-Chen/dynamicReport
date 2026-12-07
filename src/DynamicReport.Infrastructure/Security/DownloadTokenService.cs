using System.Security.Cryptography;
using System.Text;
using DynamicReport.Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace DynamicReport.Infrastructure.Security;

/// <summary>
/// 下载链接签名：token = base64url(文件名|过期时间戳) + "." + HMAC-SHA256 签名
/// 这样文件 URL 可以直接给浏览器/第三方下载，不需要再带 API Key，且会短期过期。
/// </summary>
public sealed class DownloadTokenService : IDownloadTokenService
{
    private readonly byte[] _secret;

    public DownloadTokenService(IConfiguration configuration)
    {
        // 优先使用独立密钥；未配置时回退 JWT 密钥，两者都为空则直接启动失败（不再使用源码常量）
        var secret = configuration["ApiKey:DownloadSecret"];
        if (string.IsNullOrWhiteSpace(secret))
            secret = configuration["Jwt:Secret"];

        if (string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException("必须配置 ApiKey:DownloadSecret 或 Jwt:Secret，用于导出文件下载链接签名");

        _secret = Encoding.UTF8.GetBytes(secret);
    }

    public string CreateToken(string fileName, DateTimeOffset expiresAt)
    {
        var payload = $"{fileName}|{expiresAt.ToUnixTimeSeconds()}";
        var encoded = Base64Url(Encoding.UTF8.GetBytes(payload));
        return $"{encoded}.{Sign(encoded)}";
    }

    public bool TryValidate(string token, out string fileName, out DateTimeOffset expiresAt)
    {
        fileName = "";
        expiresAt = default;
        if (string.IsNullOrWhiteSpace(token)) return false;

        var dot = token.LastIndexOf('.');
        if (dot <= 0 || dot == token.Length - 1) return false;

        var encoded = token[..dot];
        var signature = token[(dot + 1)..];
        var expected = Sign(encoded);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(signature), Encoding.UTF8.GetBytes(expected)))
            return false;

        try
        {
            var payload = Encoding.UTF8.GetString(FromBase64Url(encoded));
            var sep = payload.LastIndexOf('|');
            if (sep <= 0) return false;
            fileName = payload[..sep];
            if (!long.TryParse(payload[(sep + 1)..], out var exp)) return false;
            expiresAt = DateTimeOffset.FromUnixTimeSeconds(exp);
            return expiresAt > DateTimeOffset.UtcNow;
        }
        catch
        {
            return false;
        }
    }

    private string Sign(string encoded)
    {
        using var hmac = new HMACSHA256(_secret);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(encoded))).ToLowerInvariant();
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static byte[] FromBase64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}
