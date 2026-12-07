using DynamicReport.Domain.Enums;

namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 当前租户上下文（从 JWT 解析）
/// </summary>
public interface ICurrentTenant
{
    /// <summary>租户 ID（SuperAdmin 为 null）</summary>
    int? TenantId { get; }

    /// <summary>租户编码</summary>
    string? TenantCode { get; }

    /// <summary>租户名称</summary>
    string? TenantName { get; }

    /// <summary>是否为平台级（SuperAdmin）</summary>
    bool IsPlatform => TenantId == null;
}

/// <summary>
/// 当前登录用户上下文
/// </summary>
public interface ICurrentUser
{
    int Id { get; }
    string Username { get; }
    string Email { get; }
    string? DisplayName { get; }
    UserRole Role { get; }
    bool IsSuperAdmin => Role == UserRole.SuperAdmin;
}
