namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 导出文件下载链接的签名服务（生成短期有效的预签名 URL）
/// </summary>
public interface IDownloadTokenService
{
    string CreateToken(string fileName, DateTimeOffset expiresAt);
    bool TryValidate(string token, out string fileName, out DateTimeOffset expiresAt);
}
