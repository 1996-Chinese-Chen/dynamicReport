﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 租户（SuperAdmin 管理）
/// </summary>
[Table("tenants")]
[SugarTable("tenants")]
public class Tenant
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Required]
    [MaxLength(50)]
    [Column("code")]
    public string Code { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500)]
    [Column("logo_url")]
    public string? LogoUrl { get; set; }

    [Column("description")]
    public string? Description { get; set; }

    [MaxLength(100)]
    [Column("contact_email")]
    public string? ContactEmail { get; set; }

    [MaxLength(20)]
    [Column("contact_phone")]
    public string? ContactPhone { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("max_users")]
    public int MaxUsers { get; set; } = 100;

    [Column("max_datasources")]
    public int MaxDatasources { get; set; } = 20;

    [Column("trial_end_at")]
    public DateTime? TrialEndAt { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
