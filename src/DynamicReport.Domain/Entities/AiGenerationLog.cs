﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// AI 生成模板记录
/// </summary>
[Table("ai_generation_logs")]
[SugarTable("ai_generation_logs")]
public class AiGenerationLog
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("ai_provider_id")]
    public int? AiProviderId { get; set; }

    [Column("prompt")]
    public string? Prompt { get; set; }

    [Column("generated_template_id")]
    public int? GeneratedTemplateId { get; set; }

    [Column("sql_preview")]
    public string? SqlPreview { get; set; }

    [Column("parameters", TypeName = "jsonb")]
    public string? Parameters { get; set; }

    [Column("success")]
    public bool Success { get; set; }

    [Column("error_message")]
    public string? ErrorMessage { get; set; }

    [Column("tokens_used")]
    public int? TokensUsed { get; set; }

    [Column("duration_ms")]
    public int? DurationMs { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
