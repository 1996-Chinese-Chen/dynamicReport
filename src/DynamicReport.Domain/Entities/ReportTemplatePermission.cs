using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 报表模板的成员授权（模板设为私有后，仅被授权成员可在报表中心看到并运行）
/// </summary>
[Table("report_template_permissions")]
[SugarTable("report_template_permissions")]
public class ReportTemplatePermission
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("template_id")]
    public int TemplateId { get; set; }

    [Column("user_id")]
    public int UserId { get; set; }

    [Column("can_run")]
    public bool CanRun { get; set; } = true;

    [Column("can_export")]
    public bool CanExport { get; set; } = true;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// 报表分享链接（带参数、有效期、可选访问密码与访问次数限制）
/// </summary>
[Table("report_shares")]
[SugarTable("report_shares")]
public class ReportShare
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("template_id")]
    public int TemplateId { get; set; }

    [MaxLength(64)]
    [Column("token")]
    public string Token { get; set; } = string.Empty;

    [MaxLength(120)]
    [Column("name")]
    public string? Name { get; set; }

    [Column("parameters_json")]
    public string? ParametersJson { get; set; }

    [Column("password_hash")]
    public string? PasswordHash { get; set; }

    [Column("expires_at")]
    public DateTime? ExpiresAt { get; set; }

    [Column("max_views")]
    public int MaxViews { get; set; } = 0;

    [Column("view_count")]
    public int ViewCount { get; set; } = 0;

    [Column("allow_export")]
    public bool AllowExport { get; set; } = true;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_by")]
    public int? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>模板版本快照（每次保存生成一版，可回滚）</summary>
[Table("template_versions")]
[SugarTable("template_versions")]
public class TemplateVersion
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("template_id")]
    public int TemplateId { get; set; }

    [Column("version")]
    public int Version { get; set; }

    /// <summary>完整快照 JSON（模板字段 + 参数定义）</summary>
    [Column("snapshot")]
    public string Snapshot { get; set; } = string.Empty;

    [MaxLength(200)]
    [Column("change_summary")]
    public string? ChangeSummary { get; set; }

    [Column("created_by")]
    public int? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
