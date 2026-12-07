using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace DynamicReport.Api.Mcp;

/// <summary>
/// 内置 MCP 工具集 —— 外部 AI Agent 通过 MCP 协议调用
/// 认证：仅接受租户 API Key（X-Api-Key 或 Authorization: Bearer dr_xxx），
/// 身份一律从已鉴权 Claims 读取，不再解析未验签的 JWT。
/// </summary>
[McpServerToolType]
public sealed class ReportTools
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IServiceProvider _sp;
    private readonly IHttpContextAccessor _http;

    public ReportTools(IServiceProvider sp, IHttpContextAccessor http)
    {
        _sp = sp;
        _http = http;
    }

    // ============ 内部辅助 ============

    /// <summary>从已鉴权的 API Key Claims 读取租户 / 用户 / 模板授权范围</summary>
    private (int? TenantId, int UserId, int? ApiKeyId, IReadOnlyList<int> AllowedTemplateIds) ResolveContext()
    {
        var user = _http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
            return (null, 0, null, Array.Empty<int>());

        int? tenantId = int.TryParse(user.FindFirst("tenant_id")?.Value, out var tid) && tid > 0 ? tid : null;
        _ = int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId);
        int? apiKeyId = int.TryParse(user.FindFirst("api_key_id")?.Value, out var kid) ? kid : null;

        var ids = (user.FindFirst("template_ids")?.Value ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var v) ? v : 0)
            .Where(v => v > 0)
            .ToList();

        return (tenantId, userId, apiKeyId, ids);
    }

    /// <summary>密钥配置了模板范围时，只允许访问范围内的模板</summary>
    private static bool TemplateAllowed(int? apiKeyId, IReadOnlyList<int> allowed, int templateId)
        => apiKeyId == null || allowed.Count == 0 || allowed.Contains(templateId);

    private const string NoIdentity = "未认证：请在请求头携带租户 API Key（X-Api-Key 或 Authorization: Bearer dr_xxx）";

    private async Task<T> WithDbAsync<T>(Func<IReportDbContext, Task<T>> action)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IReportDbContext>();
        return await action(db);
    }

    private static string Ok(object data) => JsonSerializer.Serialize(data, JsonOpts);
    private static string Err(string message) => "ERROR: " + message;

    // ============ Tools ============

    [McpServerTool(Name = "list_datasources")]
    [Description("列出当前租户下所有已配置的数据源（数据库连接）。返回 id / name / dbType / description / isActive。")]
    public async Task<string> ListDataSources()
    {
        var (tenantId, _, _, _) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);

        return await WithDbAsync(async db =>
        {
            var list = await db.Db.Queryable<Domain.Entities.DataSource>()
                .Where(d => d.TenantId == tenantId)
                .OrderBy(d => d.Id)
                .Select(d => new { id = d.Id, name = d.Name, dbType = d.DbType.ToString(), description = d.Description, isActive = d.IsActive })
                .ToListAsync();
            return Ok(list);
        });
    }

    [McpServerTool(Name = "get_metadata")]
    [Description("获取指定数据源的元数据（表、字段、类型、是否可空、主键）。用于让 AI 了解库结构后再写 SQL。")]
    public async Task<string> GetMetadata(
        [Description("数据源 ID（来自 list_datasources 返回的 id）")] int dataSourceId,
        [Description("可选：只返回某张表的字段，如 users")] string? tableName = null)
    {
        var (tenantId, _, _, _) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);

        return await WithDbAsync(async db =>
        {
            var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
                .FirstAsync(d => d.Id == dataSourceId && d.TenantId == tenantId);
            if (ds == null) return Err($"数据源 {dataSourceId} 不存在或无权访问");

            var tables = await db.Db.Queryable<DataSourceMetadata>()
                .Where(m => m.DataSourceId == dataSourceId && m.MetadataType == MetadataType.Table)
                .Select(m => m.ObjectName)
                .ToListAsync();

            var colQuery = db.Db.Queryable<DataSourceMetadata>()
                .Where(m => m.DataSourceId == dataSourceId && m.MetadataType == MetadataType.Column);
            if (!string.IsNullOrWhiteSpace(tableName))
                colQuery = colQuery.Where(m => m.ObjectName == tableName);

            var cols = await colQuery
                .Select(m => new { table = m.ObjectName, column = m.ColumnName, type = m.DataType, nullable = m.IsNullable, key = m.ColumnKey })
                .ToListAsync();

            if (tables.Count == 0 && cols.Count == 0)
                return Ok(new { dataSourceId, note = "元数据为空，请先在界面点击『刷新元数据』", tables = Array.Empty<string>(), columns = Array.Empty<object>() });

            return Ok(new { dataSourceId, dbType = ds.DbType.ToString(), tables, columns = cols });
        });
    }

    [McpServerTool(Name = "execute_sql_preview")]
    [Description("在指定数据源上执行只读 SQL（仅允许 SELECT / WITH），返回列名和前 N 行数据。用于 AI 校验自己写的 SQL 是否正确。")]
    public async Task<string> ExecuteSqlPreview(
        [Description("数据源 ID")] int dataSourceId,
        [Description("只读 SQL 语句，必须以 SELECT 或 WITH 开头")] string sql,
        [Description("最多返回行数，默认 50，上限 500")] int maxRows = 50)
    {
        var (tenantId, _, _, _) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);

        var trimmed = sql.TrimStart();
        if (!trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
            return Err("安全策略：仅允许 SELECT / WITH 查询语句");

        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IReportDbContext>();
        var factory = scope.ServiceProvider.GetRequiredService<IDatasourceFactory>();

        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == dataSourceId && d.TenantId == tenantId);
        if (ds == null) return Err($"数据源 {dataSourceId} 不存在或无权访问");

        try
        {
            using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rows = await conn.QueryAsync(sql);
            sw.Stop();

            var limit = Math.Clamp(maxRows <= 0 ? 50 : maxRows, 1, 500);
            var columns = rows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();
            return Ok(new
            {
                success = true,
                columns,
                rowCount = rows.Count,
                returnedRows = Math.Min(rows.Count, limit),
                executionTimeMs = sw.ElapsedMilliseconds,
                rows = rows.Take(limit).ToList()
            });
        }
        catch (Exception ex)
        {
            return Ok(new { success = false, error = ex.Message });
        }
    }

    [McpServerTool(Name = "list_templates")]
    [Description("列出当前租户的报表模板，可按关键字过滤。")]
    public async Task<string> ListTemplates(
        [Description("可选：按名称或编码模糊搜索")] string? keyword = null)
    {
        var (tenantId, _, apiKeyId, allowedIds) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);

        return await WithDbAsync(async db =>
        {
            var q = db.Db.Queryable<ReportTemplate>().Where(t => t.TenantId == tenantId);
            if (apiKeyId != null && allowedIds.Count > 0)
            {
                var scopeIds = allowedIds.ToList();
                q = q.Where(t => scopeIds.Contains(t.Id));
            }
            if (!string.IsNullOrWhiteSpace(keyword))
                q = q.Where(t => t.Name.Contains(keyword) || t.Code.Contains(keyword));

            var list = await q.OrderByDescending(t => t.UpdatedAt)
                .Select(t => new
                {
                    id = t.Id, code = t.Code, name = t.Name, dataSourceId = t.DataSourceId,
                    category = t.Category, outputType = t.OutputType.ToString(),
                    isAiGenerated = t.IsAiGenerated, isActive = t.IsActive, updatedAt = t.UpdatedAt
                }).ToListAsync();
            return Ok(list);
        });
    }

    [McpServerTool(Name = "get_template_detail")]
    [Description("获取单个模板的完整定义，包含 SQL 正文与参数定义。")]
    public async Task<string> GetTemplateDetail(
        [Description("模板 ID")] int templateId)
    {
        var (tenantId, _, apiKeyId, allowedIds) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);

        return await WithDbAsync(async db =>
        {
            var tpl = await db.Db.Queryable<ReportTemplate>()
                .FirstAsync(t => t.Id == templateId && t.TenantId == tenantId);
            if (tpl == null) return Err($"模板 {templateId} 不存在");
            if (!TemplateAllowed(apiKeyId, allowedIds, tpl.Id))
                return Err($"当前 API Key 未被授权访问模板 {templateId}");

            var ps = await db.Db.Queryable<TemplateParameter>()
                .Where(p => p.TemplateId == templateId)
                .OrderBy(p => p.SortOrder)
                .Select(p => new
                {
                    name = p.ParamName, type = p.ParamType.ToString(),
                    source = p.SourceType.ToString(), defaultValue = p.DefaultValue,
                    fixedValue = p.FixedValue, isRequired = p.IsRequired, description = p.Description
                }).ToListAsync();

            return Ok(new
            {
                id = tpl.Id, code = tpl.Code, name = tpl.Name, dataSourceId = tpl.DataSourceId,
                sql = tpl.SqlContent, description = tpl.Description, category = tpl.Category,
                outputType = tpl.OutputType.ToString(), sheetConfigs = tpl.SheetConfigs,
                isAiGenerated = tpl.IsAiGenerated, parameters = ps
            });
        });
    }

    [McpServerTool(Name = "create_template")]
    [Description("创建一张新的报表模板。SQL 中的 @ParamName 会被自动识别为报表参数。")]
    public async Task<string> CreateTemplate(
        [Description("模板编码，租户内唯一，建议大写字母+下划线，如 SALES_BY_REGION")] string code,
        [Description("模板显示名称")] string name,
        [Description("数据源 ID")] int dataSourceId,
        [Description("SQL 查询语句，参数用 @Name 形式")] string sqlContent,
        [Description("可选：模板说明")] string? description = null,
        [Description("可选：分组/分类名")] string? category = null)
    {
        var (tenantId, userId, apiKeyId, allowedIds) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);
        if (apiKeyId != null && allowedIds.Count > 0)
            return Err("当前 API Key 仅被授权访问指定模板，不能创建新模板");

        if (string.IsNullOrWhiteSpace(code)) return Err("code 不能为空");
        if (string.IsNullOrWhiteSpace(name)) return Err("name 不能为空");
        if (string.IsNullOrWhiteSpace(sqlContent)) return Err("sqlContent 不能为空");

        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IReportDbContext>();

        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == dataSourceId && d.TenantId == tenantId);
        if (ds == null) return Err($"数据源 {dataSourceId} 不存在或无权访问");

        var upperCode = code.Trim().ToUpperInvariant();
        var dup = await db.Db.Queryable<ReportTemplate>().AnyAsync(t => t.TenantId == tenantId && t.Code == upperCode);
        if (dup) return Err($"模板编码 {upperCode} 已存在");

        var tpl = new ReportTemplate
        {
            TenantId = tenantId.Value,
            Code = upperCode,
            Name = name.Trim(),
            DataSourceId = dataSourceId,
            SqlContent = sqlContent,
            Description = description,
            Category = category,
            OutputType = OutputType.Table,
            IsActive = true,
            IsAiGenerated = true,
            CreatedBy = userId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        await db.InsertAsync(tpl);

        // 自动提取 @Param 参数
        var names = ExtractParams(sqlContent);
        if (names.Count > 0)
        {
            var list = names.Select((n, i) => new TemplateParameter
            {
                TenantId = tenantId.Value,
                TemplateId = tpl.Id,
                ParamName = "@" + n,
                ParamType = ParameterType.String,
                SourceType = ParameterSource.External,
                IsRequired = true,
                SortOrder = i,
                Description = $"参数 {n}"
            }).ToList();
            await db.InsertListAsync(list);
        }

        return Ok(new
        {
            success = true,
            templateId = tpl.Id,
            code = tpl.Code,
            name = tpl.Name,
            detectedParameters = names.Select(n => "@" + n).ToArray()
        });
    }

    [McpServerTool(Name = "update_template")]
    [Description("更新已有报表模板的 SQL 或名称等信息，并重新提取参数。")]
    public async Task<string> UpdateTemplate(
        [Description("要更新的模板 ID")] int templateId,
        [Description("可选：新的 SQL，若不传则保留原 SQL")] string? sqlContent = null,
        [Description("可选：新的名称")] string? name = null,
        [Description("可选：新的说明")] string? description = null,
        [Description("可选：新的分类")] string? category = null)
    {
        var (tenantId, _, apiKeyId, allowedIds) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);

        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IReportDbContext>();

        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == templateId && t.TenantId == tenantId);
        if (tpl == null) return Err($"模板 {templateId} 不存在");
        if (!TemplateAllowed(apiKeyId, allowedIds, tpl.Id))
            return Err($"当前 API Key 未被授权修改模板 {templateId}");

        if (!string.IsNullOrWhiteSpace(name)) tpl.Name = name.Trim();
        if (description != null) tpl.Description = description;
        if (category != null) tpl.Category = category;

        var sqlChanged = !string.IsNullOrWhiteSpace(sqlContent);
        if (sqlChanged) tpl.SqlContent = sqlContent!;
        tpl.UpdatedAt = DateTime.UtcNow;

        await db.UpdateAsync(tpl);

        if (sqlChanged)
        {
            await db.DeleteWhereAsync<TemplateParameter>(p => p.TemplateId == tpl.Id);
            var names = ExtractParams(tpl.SqlContent);
            if (names.Count > 0)
            {
                var list = names.Select((n, i) => new TemplateParameter
                {
                    TenantId = tenantId.Value,
                    TemplateId = tpl.Id,
                    ParamName = "@" + n,
                    ParamType = ParameterType.String,
                    SourceType = ParameterSource.External,
                    IsRequired = true,
                    SortOrder = i,
                    Description = $"参数 {n}"
                }).ToList();
                await db.InsertListAsync(list);
            }
        }

        var finalParams = await db.Db.Queryable<TemplateParameter>()
            .Where(p => p.TemplateId == tpl.Id).Select(p => p.ParamName).ToListAsync();

        return Ok(new { success = true, templateId = tpl.Id, parameters = finalParams });
    }

    [McpServerTool(Name = "test_datasource")]
    [Description("测试数据源连接是否可用，返回数据库版本或错误信息。")]
    public async Task<string> TestDataSource(
        [Description("数据源 ID")] int dataSourceId)
    {
        var (tenantId, _, _, _) = ResolveContext();
        if (tenantId == null) return Err(NoIdentity);

        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IReportDbContext>();
        var factory = scope.ServiceProvider.GetRequiredService<IDatasourceFactory>();

        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == dataSourceId && d.TenantId == tenantId);
        if (ds == null) return Err($"数据源 {dataSourceId} 不存在或无权访问");

        try
        {
            using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);
            var version = await conn.ExecuteScalarAsync(ds.DbType switch
            {
                DynamicReport.Domain.Enums.DbType.PostgreSql => "SELECT version()",
                DynamicReport.Domain.Enums.DbType.MySql => "SELECT VERSION()",
                DynamicReport.Domain.Enums.DbType.SqlServer => "SELECT @@VERSION",
                DynamicReport.Domain.Enums.DbType.Oracle => "SELECT BANNER FROM v$version WHERE rownum = 1",
                DynamicReport.Domain.Enums.DbType.Sqlite => "SELECT sqlite_version()",
                _ => "SELECT 1"
            });
            return Ok(new { success = true, dbType = ds.DbType.ToString(), serverVersion = version?.ToString() });
        }
        catch (Exception ex)
        {
            return Ok(new { success = false, dbType = ds.DbType.ToString(), error = ex.Message });
        }
    }

    private static List<string> ExtractParams(string sql)
    {
        if (string.IsNullOrEmpty(sql)) return new List<string>();
        var ms = Regex.Matches(sql, @"(?<![@a-zA-Z0-9_])@([a-zA-Z_][a-zA-Z0-9_]*)");
        return ms.Select(m => m.Groups[1].Value).Distinct().ToList();
    }
}
