﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// AI Provider 配置（每个租户独立）
/// </summary>
[Table("ai_providers")]
[SugarTable("ai_providers")]
public class AiProvider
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

    [Column("provider_type")]
    public Enums.AiProviderType ProviderType { get; set; }

    [MaxLength(500)]
    [Column("endpoint_url")]
    public string? EndpointUrl { get; set; }

    [Column("api_key")]
    public string? ApiKey { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("model_name")]
    public string ModelName { get; set; } = string.Empty;

    [Column("max_tokens")]
    public int MaxTokens { get; set; } = 4096;

    [Column("temperature")]
    public decimal Temperature { get; set; } = 0.3m;

    [Column("is_default")]
    public bool IsDefault { get; set; } = false;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    /// <summary>系统提示词（可自定义 AI 生成 SQL 的风格约束）</summary>
    [Column("system_prompt")]
    public string? SystemPrompt { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
