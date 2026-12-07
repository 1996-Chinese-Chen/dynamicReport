using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DynamicReport.Domain.Entities;

/// <summary>
/// 外部 MCP Server 配置（每个租户可挂载多个外部 MCP，供 AI 编排时调用）
/// </summary>
[Table("external_mcp_servers")]
[SugarTable("external_mcp_servers")]
public class ExternalMcpServer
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

    /// <summary>sse | streamable-http | stdio</summary>
    [Required]
    [MaxLength(20)]
    [Column("transport")]
    public string Transport { get; set; } = "sse";

    [MaxLength(500)]
    [Column("endpoint_url")]
    public string? EndpointUrl { get; set; }

    [MaxLength(100)]
    [Column("auth_header")]
    public string? AuthHeader { get; set; }

    [MaxLength(500)]
    [Column("auth_token")]
    public string? AuthToken { get; set; }

    [MaxLength(500)]
    [Column("description")]
    public string? Description { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
