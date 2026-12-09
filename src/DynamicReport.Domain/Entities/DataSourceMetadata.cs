﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DynamicReport.Domain.Enums;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 数据源元数据缓存（表/视图/字段/函数）
/// </summary>
[Table("datasource_metadata")]
[SugarTable("datasource_metadata")]
public class DataSourceMetadata
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("datasource_id")]
    public int DataSourceId { get; set; }

    [Column("metadata_type")]
    public MetadataType MetadataType { get; set; }

    [MaxLength(100)]
    [Column("schema_name")]
    public string? SchemaName { get; set; }

    [MaxLength(200)]
    [Column("object_name")]
    public string? ObjectName { get; set; }

    [MaxLength(200)]
    [Column("column_name")]
    public string? ColumnName { get; set; }

    [MaxLength(100)]
    [Column("data_type")]
    public string? DataType { get; set; }

    [Column("is_nullable")]
    public bool? IsNullable { get; set; }

    [MaxLength(20)]
    [Column("column_key")]
    public string? ColumnKey { get; set; }

    /// <summary>JSONB 存储额外信息（长度/精度/索引/默认值等）</summary>
    [Column("extra", TypeName = "jsonb")]
    public string? Extra { get; set; }

    [Column("description")]
    public string? Description { get; set; }

    [Column("cached_at")]
    public DateTime CachedAt { get; set; } = DateTime.UtcNow;
}
