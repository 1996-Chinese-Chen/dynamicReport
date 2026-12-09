﻿﻿﻿﻿﻿﻿﻿﻿using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DynamicReport.Domain.Enums;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 模板参数
/// </summary>
[Table("template_parameters")]
[SugarTable("template_parameters")]
public class TemplateParameter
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
    [Column("param_name")]
    public string ParamName { get; set; } = string.Empty;

    [Column("param_type")]
    public ParameterType ParamType { get; set; }

    [Column("default_value")]
    public string? DefaultValue { get; set; }

    [Column("is_required")]
    public bool IsRequired { get; set; } = false;

    [Column("source_type")]
    public ParameterSource SourceType { get; set; } = ParameterSource.External;

    [Column("fixed_value")]
    public string? FixedValue { get; set; }

    [Column("description")]
    public string? Description { get; set; }

    /// <summary>界面上显示的名称（不填则显示参数名）</summary>
    [Column("display_name")]
    public string? DisplayName { get; set; }

    /// <summary>控件类型：input / number / select / multi / date / datetime / switch</summary>
    [Column("control_type")]
    public string ControlType { get; set; } = "input";

    /// <summary>下拉选项（JSON 数组，如 [{"label":"华东","value":"east"}]）</summary>
    [Column("options_json")]
    public string? OptionsJson { get; set; }

    /// <summary>动态下拉选项 SQL（返回 label / value 两列），优先于 OptionsJson</summary>
    [Column("options_sql")]
    public string? OptionsSql { get; set; }

    [Column("sort_order")]
    public int SortOrder { get; set; } = 0;
}
