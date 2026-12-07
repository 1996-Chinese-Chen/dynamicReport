using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 定时报表任务：按 Cron 定时执行模板，并把结果推送到邮件 / 飞书。
/// </summary>
[Table("report_schedules")]
[SugarTable("report_schedules")]
public class ReportSchedule
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("template_id")]
    public int TemplateId { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>5 段 Cron：分 时 日 月 周，例如 0 8 * * *</summary>
    [Required]
    [MaxLength(100)]
    [Column("cron")]
    public string Cron { get; set; } = "0 8 * * *";

    [MaxLength(60)]
    [Column("time_zone")]
    public string TimeZone { get; set; } = "Asia/Shanghai";

    /// <summary>xlsx / csv / json</summary>
    [MaxLength(10)]
    [Column("format")]
    public string Format { get; set; } = "xlsx";

    /// <summary>执行参数（JSON 对象）</summary>
    [Column("parameters_json")]
    public string? ParametersJson { get; set; }

    /// <summary>推送渠道（JSON 数组），例如 [{"type":"email","to":["a@b.com"]},{"type":"feishu","webhook":"..."}]</summary>
    [Column("channels_json")]
    public string? ChannelsJson { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("last_run_at")]
    public DateTime? LastRunAt { get; set; }

    [Column("next_run_at")]
    public DateTime? NextRunAt { get; set; }

    /// <summary>success / failed / running</summary>
    [MaxLength(20)]
    [Column("last_status")]
    public string? LastStatus { get; set; }

    [Column("last_error")]
    public string? LastError { get; set; }

    [Column("created_by")]
    public int? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
