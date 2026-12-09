﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DynamicReport.Domain.Enums;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 数据源（每个租户独立）
/// </summary>
[Table("data_sources")]
[SugarTable("data_sources")]
public class DataSource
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

    [Column("db_type")]
    public Enums.DbType DbType { get; set; }

    [Required]
    [Column("connection_string")]
    public string ConnectionString { get; set; } = string.Empty;

    [Column("description")]
    public string? Description { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_by")]
    public int? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
