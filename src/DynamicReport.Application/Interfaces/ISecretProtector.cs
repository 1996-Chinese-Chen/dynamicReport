namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 数据源连接串 / AI Key / 外部 MCP Token 等敏感配置的加密存储。
/// 未配置密钥时保持明文（向后兼容）。
/// </summary>
public interface ISecretProtector
{
    /// <summary>是否已启用加密</summary>
    bool Enabled { get; }

    /// <summary>加密明文；已加密或未启用时原样返回</summary>
    string Encrypt(string? plaintext);

    /// <summary>解密；非密文原样返回，密文但未配置密钥会抛异常</summary>
    string Decrypt(string? value);

    /// <summary>判断是否为本系统的密文格式</summary>
    bool IsEncrypted(string? value);
}
