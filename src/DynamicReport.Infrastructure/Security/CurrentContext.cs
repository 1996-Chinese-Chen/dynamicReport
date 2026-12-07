using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Enums;

namespace DynamicReport.Infrastructure.Security;

/// <summary>
/// 当前上下文实现（Scoped 生命周期，从 JWT 中间件注入）
/// </summary>
public class CurrentContext : ICurrentTenant, ICurrentUser, ICurrentApiKey
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string? DisplayName { get; set; }
    public UserRole Role { get; set; }
    public int? TenantId { get; set; }
    public string? TenantCode { get; set; }
    public string? TenantName { get; set; }

    // ===== API Key 调用上下文 =====
    public bool IsApiKey { get; set; }
    public int? ApiKeyId { get; set; }
    public IReadOnlyList<int> AllowedTemplateIds { get; set; } = Array.Empty<int>();
    public int RateLimitPerMinute { get; set; } = 60;
    public int DailyQuota { get; set; } = 10000;
    public string? IpWhitelist { get; set; }

    public bool CanAccessTemplate(int templateId) =>
        !IsApiKey || AllowedTemplateIds.Count == 0 || AllowedTemplateIds.Contains(templateId);
}
