using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 租户 API 密钥（第三方系统调用报表用）
/// 明文只在创建时返回一次，库中仅保存 SHA-256 哈希
/// </summary>
[Table("api_keys")]
[SugarTable("api_keys")]
public class ApiKey
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>密钥前缀（明文，用于列表展示，例如 dr_a1b2c3d4）</summary>
    [MaxLength(24)]
    [Column("key_prefix")]
    public string KeyPrefix { get; set; } = string.Empty;

    /// <summary>密钥 SHA-256（十六进制）</summary>
    [Required]
    [MaxLength(64)]
    [Column("key_hash")]
    public string KeyHash { get; set; } = string.Empty;

    /// <summary>可调用的模板 ID 列表（JSON 数组）；为空表示该租户全部模板</summary>
    [Column("template_ids")]
    public string? TemplateIds { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("expires_at")]
    public DateTime? ExpiresAt { get; set; }

    [Column("last_used_at")]
    public DateTime? LastUsedAt { get; set; }

    /// <summary>每分钟最多调用次数</summary>
    [Column("rate_limit_per_minute")]
    public int RateLimitPerMinute { get; set; } = 60;

    /// <summary>每日调用上限</summary>
    [Column("daily_quota")]
    public int DailyQuota { get; set; } = 10000;

    /// <summary>IP 白名单，逗号分隔，支持 192.168.1.* 形式；为空表示不限制</summary>
    [Column("ip_whitelist")]
    public string? IpWhitelist { get; set; }

    [Column("created_by")]
    public int? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
