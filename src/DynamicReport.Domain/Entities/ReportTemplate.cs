﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DynamicReport.Domain.Enums;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 报表模板（每个租户独立）
/// </summary>
[Table("report_templates")]
[SugarTable("report_templates")]
public class ReportTemplate
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("code")]
    public string Code { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("datasource_id")]
    public int DataSourceId { get; set; }

    [Required]
    [Column("sql_content")]
    public string SqlContent { get; set; } = string.Empty;

    [Column("description")]
    public string? Description { get; set; }

    [MaxLength(100)]
    [Column("category")]
    public string? Category { get; set; }

    [Column("output_type")]
    public OutputType OutputType { get; set; } = OutputType.Table;

    /// <summary>图表配置 JSON（可选）</summary>
    [Column("chart_config", TypeName = "jsonb")]
    public string? ChartConfig { get; set; }

    /// <summary>★ 多 Sheet + Excel 样式配置 JSON</summary>
    [Column("sheet_configs", TypeName = "jsonb")]
    public string? SheetConfigs { get; set; }

    /// <summary>标签数组 JSON（方便 AI 检索）</summary>
    [Column("tags", TypeName = "jsonb")]
    public string? Tags { get; set; }

    [Column("ai_prompt")]
    public string? AiPrompt { get; set; }

    [Column("is_ai_generated")]
    public bool IsAiGenerated { get; set; } = false;

    /// <summary>查询超时秒数（0 表示不限制），防止复杂报表把连接和线程占满</summary>
    [Column("timeout_seconds")]
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>单次查询最多返回行数，0 表示不限制（超出会被截断并提示）</summary>
    [Column("max_rows")]
    public int MaxRows { get; set; } = 100000;

    /// <summary>结果缓存秒数，0 表示不缓存</summary>
    [Column("cache_seconds")]
    public int CacheSeconds { get; set; } = 0;

    /// <summary>缓存版本号，手动清空缓存时递增使旧结果失效</summary>
    [Column("cache_version")]
    public int CacheVersion { get; set; } = 0;

    /// <summary>分页方式：Client 取全量后内存分页；Server 由数据库分页（大数据量）</summary>
    [Column("paging_mode")]
    public string PagingMode { get; set; } = "Client";

    /// <summary>是否在报表中心对全部租户成员可见（关闭后需单独授权）</summary>
    [Column("is_public")]
    public bool IsPublic { get; set; } = true;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_by")]
    public int? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
