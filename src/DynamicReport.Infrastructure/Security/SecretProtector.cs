using System.Security.Cryptography;
using System.Text;
using DynamicReport.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DynamicReport.Infrastructure.Security;

/// <summary>
/// 敏感配置静态加密（AES-256-GCM）。
/// 密文格式：enc:v1:base64(nonce[12] | cipher | tag[16])。
/// 密钥从 Security:EncryptionKey 读取（base64 编码的 32 字节）；
/// 未配置时只告警、按明文处理，保证老部署可以平滑升级。
/// </summary>
public sealed class SecretProtector : ISecretProtector
{
    /// <summary>密文前缀，供迁移工具识别已加密的配置</summary>
    public const string Prefix = "enc:v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[]? _key;

    public SecretProtector(IConfiguration configuration, ILogger<SecretProtector> logger)
    {
        var raw = configuration["Security:EncryptionKey"];
        if (string.IsNullOrWhiteSpace(raw))
        {
            logger.LogWarning("未配置 Security:EncryptionKey，数据源连接串 / AI Key 将以明文存储；生产环境请配置 base64 的 32 字节密钥");
            return;
        }

        try
        {
            _key = Convert.FromBase64String(raw.Trim());
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Security:EncryptionKey 必须是 base64 编码的 32 字节密钥");
        }

        if (_key.Length != 32)
            throw new InvalidOperationException("Security:EncryptionKey 必须是 base64 编码的 32 字节密钥");
    }

    public bool Enabled => _key != null;

    public string Encrypt(string? plaintext)
    {
        if (string.IsNullOrEmpty(plaintext) || _key == null || IsEncrypted(plaintext))
            return plaintext ?? "";

        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag);

        var payload = new byte[NonceSize + cipher.Length + TagSize];
        Buffer.BlockCopy(nonce, 0, payload, 0, NonceSize);
        Buffer.BlockCopy(cipher, 0, payload, NonceSize, cipher.Length);
        Buffer.BlockCopy(tag, 0, payload, NonceSize + cipher.Length, TagSize);

        return Prefix + Convert.ToBase64String(payload);
    }

    public string Decrypt(string? value)
    {
        if (string.IsNullOrEmpty(value) || !IsEncrypted(value))
            return value ?? "";

        if (_key == null)
            throw new InvalidOperationException("检测到加密配置，但未设置 Security:EncryptionKey，无法解密");

        try
        {
            var payload = Convert.FromBase64String(value[Prefix.Length..]);
            if (payload.Length <= NonceSize + TagSize)
                throw new InvalidOperationException("密文长度不正确");

            var nonce = payload.AsSpan(0, NonceSize);
            var cipher = payload.AsSpan(NonceSize, payload.Length - NonceSize - TagSize);
            var tag = payload.AsSpan(payload.Length - TagSize, TagSize);
            var plain = new byte[cipher.Length];

            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("敏感配置解密失败：Security:EncryptionKey 可能已更换");
        }
    }

    public bool IsEncrypted(string? value) =>
        value?.StartsWith(Prefix, StringComparison.Ordinal) == true;
}
