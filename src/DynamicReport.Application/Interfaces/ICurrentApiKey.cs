namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 当前请求是否为 API Key 调用，以及它被授权的模板范围
/// </summary>
public interface ICurrentApiKey
{
    bool IsApiKey { get; }
    int? ApiKeyId { get; }
    /// <summary>授权模板 ID；为空表示全部模板</summary>
    IReadOnlyList<int> AllowedTemplateIds { get; }

    /// <summary>每分钟调用上限</summary>
    int RateLimitPerMinute { get; }

    /// <summary>每日调用上限</summary>
    int DailyQuota { get; }

    /// <summary>IP 白名单（逗号分隔，支持 * 通配）；为空表示不限制</summary>
    string? IpWhitelist { get; }

    bool CanAccessTemplate(int templateId);
}
