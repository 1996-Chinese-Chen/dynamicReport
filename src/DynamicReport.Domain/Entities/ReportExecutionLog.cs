﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DynamicReport.Domain.Enums;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 报表执行日志
/// </summary>
[Table("report_execution_logs")]
[SugarTable("report_execution_logs")]
public class ReportExecutionLog
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("template_id")]
    public int TemplateId { get; set; }

    [Column("executed_by")]
    public int? ExecutedBy { get; set; }

    /// <summary>实际执行的参数 JSON</summary>
    [Column("executed_params", TypeName = "jsonb")]
    public string? ExecutedParams { get; set; }

    [Column("row_count")]
    public int? RowCount { get; set; }

    [Column("execution_time_ms")]
    public int? ExecutionTimeMs { get; set; }

    [MaxLength(20)]
    [Column("output_format")]
    public string OutputFormat { get; set; } = "Json";

    [Column("status")]
    public ExecutionStatus Status { get; set; }

    [Column("error_message")]
    public string? ErrorMessage { get; set; }

    [Column("executed_at")]
    public DateTime ExecutedAt { get; set; } = DateTime.UtcNow;
}
