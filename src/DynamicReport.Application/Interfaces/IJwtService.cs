namespace DynamicReport.Application.Interfaces;

/// <summary>
/// JWT 服务
/// </summary>
public interface IJwtService
{
    /// <summary>生成 Token</summary>
    string GenerateToken(JwtUserInfo user);

    /// <summary>从 Token 解析用户信息</summary>
    JwtUserInfo? ParseToken(string token);
}

/// <summary>JWT 中的用户信息（从 Token payload 反序列化）</summary>
public record JwtUserInfo(
    int Id,
    string Username,
    string Email,
    string? DisplayName,
    int Role,                  // UserRole 枚举值
    int? TenantId,
    string? TenantCode,
    string? TenantName);
