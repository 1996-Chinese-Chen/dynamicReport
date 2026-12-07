using DynamicReport.Application.Commands.Report;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Template;

public record SaveTemplateCommand(
    int? Id, string Code, string Name, int DataSourceId, string SqlContent,
    string? Description = null, string? Category = null,
    OutputType OutputType = OutputType.Table, string? SheetConfigs = null,
    List<TemplateParameterInput>? Parameters = null,
    string? ChartConfig = null,
    int TimeoutSeconds = 120, int MaxRows = 100000, int CacheSeconds = 0,
    string PagingMode = "Client", bool IsPublic = true,
    string? ChangeSummary = null)
    : IRequest<ApiResponse<SaveTemplateResult>>;
public record SaveTemplateResult(int Id, string Code);

/// <summary>前端提交的参数定义</summary>
public record TemplateParameterInput(
    string ParamName, ParameterType ParamType = ParameterType.String,
    ParameterSource SourceType = ParameterSource.External,
    string? DefaultValue = null, string? FixedValue = null,
    bool IsRequired = true, string? Description = null,
    string? DisplayName = null, string ControlType = "input",
    string? OptionsJson = null, string? OptionsSql = null);

public record DeleteTemplateCommand(int Id) : IRequest<ApiResponse>;

public record GetTemplateListQuery(
    int PageIndex = 1, int PageSize = 20, string? Keyword = null,
    int? DataSourceId = null, string? Category = null)
    : IRequest<ApiResponse<PagedResponse<TemplateListItem>>>;
public record TemplateListItem(
    int Id, string Code, string Name, int DataSourceId, string DataSourceName,
    string? Category, OutputType OutputType, int ParameterCount,
    bool IsAiGenerated, bool IsActive, DateTime UpdatedAt,
    bool IsPublic = true, int CacheSeconds = 0);

public record GetTemplateDetailQuery(int Id)
    : IRequest<ApiResponse<TemplateDetail>>;
public record TemplateDetail(
    int Id, string Code, string Name, int DataSourceId, string DataSourceName,
    string SqlContent, string? Description, string? Category, OutputType OutputType,
    string? SheetConfigs, List<ParameterDetail> Parameters,
    DateTime CreatedAt, DateTime UpdatedAt,
    string? ChartConfig = null, int TimeoutSeconds = 120, int MaxRows = 100000,
    int CacheSeconds = 0, string PagingMode = "Client", bool IsPublic = true);
public record ParameterDetail(
    int Id, string ParamName, ParameterType ParamType, string? DefaultValue,
    bool IsRequired, ParameterSource SourceType, string? FixedValue, string? Description,
    string? DisplayName = null, string ControlType = "input",
    string? OptionsJson = null, string? OptionsSql = null);

public record PreviewSqlCommand(
    int DataSourceId, string Sql, Dictionary<string, object?>? Parameters = null, int MaxRows = 100,
    Dictionary<string, string>? ParameterTypes = null)
    : IRequest<ApiResponse<SqlPreviewResult>>;
public record SqlPreviewResult(
    List<string> Columns, List<Dictionary<string, object?>> Rows, int TotalRows, int ExecutionTimeMs);

/// <summary>
/// SQL 参数解析工具。
/// 复杂报表 SQL 里经常出现字符串常量（如 'a@b.com'）、注释、PostgreSQL 的 @&gt; / @@ 运算符，
/// 简单正则会把它们误当成参数，这里按字符串/注释分段扫描，只识别真正的 @参数。
/// </summary>
public static class SqlParamExtractor
{
    public static List<string> Extract(string? sql)
    {
        var names = new List<string>();
        if (string.IsNullOrEmpty(sql)) return names;
        Scan(sql, names, replaceForOracle: false);
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Oracle 使用 :name 绑定变量，按同样的扫描规则替换（不碰字符串与注释）</summary>
    public static string ReplaceBindVariablesForOracle(string sql) =>
        string.IsNullOrEmpty(sql) ? sql : Scan(sql, null, replaceForOracle: true);

    /// <summary>
    /// 只重写真正的参数占位符（多选参数展开成 (@p_0,@p_1) 时使用），
    /// 字符串常量 / 注释中的同名文本不会被替换。
    /// </summary>
    public static string RewriteParameters(string sql, Func<string, string> map) =>
        string.IsNullOrEmpty(sql) ? sql : Scan(sql, null, replaceForOracle: false, map);

    /// <summary>把 SQL 拆成「普通文本 / 字符串 / 注释 / 参数」，避免误判</summary>
    private static string Scan(
        string sql, List<string>? names, bool replaceForOracle,
        Func<string, string>? rewrite = null)
    {
        var sb = new System.Text.StringBuilder(sql.Length + 16);
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];

            // 单引号字符串（'' 转义）
            if (c == '\'')
            {
                var start = i++;
                while (i < sql.Length)
                {
                    if (sql[i] == '\'' )
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == '\'') { i += 2; continue; }
                        i++; break;
                    }
                    i++;
                }
                sb.Append(sql, start, i - start);
                continue;
            }

            // 双引号标识符（"" 转义），里面可能有 @ 但不是参数
            if (c == '"')
            {
                var start = i++;
                while (i < sql.Length)
                {
                    if (sql[i] == '"')
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == '"') { i += 2; continue; }
                        i++; break;
                    }
                    i++;
                }
                sb.Append(sql, start, i - start);
                continue;
            }

            // 行注释
            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                var start = i;
                while (i < sql.Length && sql[i] != '\n') i++;
                sb.Append(sql, start, i - start);
                continue;
            }

            // 块注释
            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var start = i;
                i += 2;
                while (i + 1 < sql.Length && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                i = Math.Min(sql.Length, i + 2);
                sb.Append(sql, start, i - start);
                continue;
            }

            // PostgreSQL 美元引用字符串 $$...$$ / $tag$...$tag$
            if (c == '$')
            {
                var tagEnd = sql.IndexOf('$', i + 1);
                if (tagEnd > i)
                {
                    var tag = sql.Substring(i, tagEnd - i + 1);
                    if (tag.Length <= 40 && tag.Skip(1).All(ch => char.IsLetterOrDigit(ch) || ch == '_'))
                    {
                        var end = sql.IndexOf(tag, tagEnd + 1, StringComparison.Ordinal);
                        if (end > 0)
                        {
                            var len = end + tag.Length - i;
                            sb.Append(sql, i, len);
                            i += len;
                            continue;
                        }
                    }
                }
            }

            if (c == '@')
            {
                // @@ 系统变量 / @> JSON 运算符等保持原样
                if (i + 1 < sql.Length && (sql[i + 1] == '@' || !(char.IsLetter(sql[i + 1]) || sql[i + 1] == '_')))
                {
                    sb.Append(c); i++; continue;
                }

                var p = i + 1;
                while (p < sql.Length && (char.IsLetterOrDigit(sql[p]) || sql[p] == '_')) p++;
                var name = sql.Substring(i + 1, p - i - 1);
                names?.Add(name);

                if (rewrite != null) sb.Append(rewrite(name));
                else if (replaceForOracle) sb.Append(':').Append(name);
                else sb.Append('@').Append(name);

                i = p;
                continue;
            }

            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }
}

public class SaveTemplateHandler(
    IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<SaveTemplateCommand, ApiResponse<SaveTemplateResult>>
{
    public async Task<ApiResponse<SaveTemplateResult>> Handle(SaveTemplateCommand cmd, CancellationToken ct)
    {
        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == cmd.DataSourceId && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse<SaveTemplateResult>.Fail("数据源不存在或无权访问", "NOT_FOUND");

        // 只读校验：报表 SQL（含多 Sheet 的独立 SQL）只能是查询语句
        var sqlError = Security.SqlGuard.Validate(cmd.SqlContent)
                       ?? Security.SqlGuard.ValidateSheetConfigs(cmd.SheetConfigs);
        if (sqlError != null)
            return ApiResponse<SaveTemplateResult>.Fail(sqlError, "SQL_NOT_ALLOWED");

        // 编码在租户内唯一：预检查返回友好错误，避免唯一索引冲突抛 500。
        // 注意：可空判断（HasValue/Value）必须放在表达式树外，否则 SqlSugar 会翻译出非法 SQL。
        var code = (cmd.Code ?? string.Empty).Trim().ToUpperInvariant();
        var codeQuery = db.Db.Queryable<ReportTemplate>()
            .Where(t => t.TenantId == tenant.TenantId && t.Code == code);
        if (cmd.Id.HasValue) codeQuery = codeQuery.Where(t => t.Id != cmd.Id.Value);
        if (await codeQuery.AnyAsync())
            return ApiResponse<SaveTemplateResult>.Fail("模板编码已存在", "TEMPLATE_CODE_EXISTS");

        ReportTemplate tpl;
        if (cmd.Id.HasValue)
        {
            tpl = await db.Db.Queryable<ReportTemplate>()
                .FirstAsync(t => t.Id == cmd.Id.Value && t.TenantId == tenant.TenantId);
            if (tpl == null) return ApiResponse<SaveTemplateResult>.Fail("模板不存在", "NOT_FOUND");

            tpl.Name = cmd.Name; tpl.Code = cmd.Code.ToUpper();
            tpl.SqlContent = cmd.SqlContent; tpl.Description = cmd.Description;
            tpl.Category = cmd.Category; tpl.OutputType = cmd.OutputType;
            tpl.SheetConfigs = cmd.SheetConfigs; tpl.DataSourceId = cmd.DataSourceId;
            tpl.ChartConfig = cmd.ChartConfig;
            tpl.TimeoutSeconds = Math.Clamp(cmd.TimeoutSeconds, 0, 3600);
            tpl.MaxRows = Math.Clamp(cmd.MaxRows, 0, 5_000_000);
            tpl.CacheSeconds = Math.Clamp(cmd.CacheSeconds, 0, 86400);
            tpl.PagingMode = cmd.PagingMode.Equals("Server", StringComparison.OrdinalIgnoreCase) ? "Server" : "Client";
            tpl.IsPublic = cmd.IsPublic;
            tpl.UpdatedAt = DateTime.UtcNow;
            await db.UpdateAsync(tpl);
            await db.DeleteWhereAsync<TemplateParameter>(p => p.TemplateId == tpl.Id);
        }
        else
        {
            tpl = new ReportTemplate
            {
                TenantId = tenant.TenantId!.Value, Code = cmd.Code.ToUpper(), Name = cmd.Name,
                DataSourceId = cmd.DataSourceId, SqlContent = cmd.SqlContent,
                Description = cmd.Description, Category = cmd.Category,
                OutputType = cmd.OutputType, SheetConfigs = cmd.SheetConfigs,
                ChartConfig = cmd.ChartConfig,
                TimeoutSeconds = Math.Clamp(cmd.TimeoutSeconds, 0, 3600),
                MaxRows = Math.Clamp(cmd.MaxRows, 0, 5_000_000),
                CacheSeconds = Math.Clamp(cmd.CacheSeconds, 0, 86400),
                PagingMode = cmd.PagingMode.Equals("Server", StringComparison.OrdinalIgnoreCase) ? "Server" : "Client",
                IsPublic = cmd.IsPublic,
                CreatedBy = user.Id, CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow, IsActive = true
            };
            await db.InsertAsync(tpl);
        }

        var paramNames = SqlParamExtractor.Extract(cmd.SqlContent);

        // 以「前端提交的定义」为准，同时补齐 SQL 里新出现但未提交的参数：
        // 否则用户手改 SQL 后直接保存，执行时会报“必须声明变量 @xxx”
        var submitted = cmd.Parameters ?? new List<TemplateParameterInput>();
        var submittedNames = submitted
            .Select(p => (p.ParamName.StartsWith('@') ? p.ParamName : "@" + p.ParamName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        List<TemplateParameter> parameters;
        if (submitted.Count > 0)
        {
            parameters = submitted
                .Select((p, idx) => new TemplateParameter
                {
                    TenantId = tenant.TenantId!.Value,
                    TemplateId = tpl.Id,
                    ParamName = p.ParamName.StartsWith('@') ? p.ParamName : "@" + p.ParamName,
                    ParamType = p.ParamType,
                    SourceType = p.SourceType,
                    DefaultValue = p.DefaultValue,
                    FixedValue = p.FixedValue,
                    IsRequired = p.IsRequired,
                    Description = p.Description,
                    DisplayName = p.DisplayName,
                    ControlType = string.IsNullOrWhiteSpace(p.ControlType) ? "input" : p.ControlType,
                    OptionsJson = p.OptionsJson,
                    OptionsSql = p.OptionsSql,
                    SortOrder = idx
                })
                .ToList();

            foreach (var name in paramNames.Where(n => !submittedNames.Contains("@" + n)))
            {
                var isDate = System.Text.RegularExpressions.Regex.IsMatch(
                    name, "date|time|day|month|year|start|end|from|to", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                parameters.Add(new TemplateParameter
                {
                    TenantId = tenant.TenantId!.Value, TemplateId = tpl.Id,
                    ParamName = "@" + name,
                    ParamType = isDate ? ParameterType.DateOnly : ParameterType.String,
                    SourceType = ParameterSource.External,
                    DefaultValue = isDate ? DateTime.UtcNow.ToString("yyyy-MM-dd") : null,
                    IsRequired = true,
                    SortOrder = parameters.Count,
                    Description = "由 SQL 自动识别"
                });
            }
        }
        else
        {
            parameters = paramNames.Select((name, idx) => new TemplateParameter
            {
                TenantId = tenant.TenantId!.Value, TemplateId = tpl.Id,
                ParamName = "@" + name, ParamType = ParameterType.String,
                SourceType = ParameterSource.External, IsRequired = true,
                SortOrder = idx, Description = $"参数 {name}"
            }).ToList();
        }

        if (parameters.Count > 0) await db.InsertListAsync(parameters);

        await WriteVersionAsync(tpl, parameters, cmd.ChangeSummary);

        return ApiResponse<SaveTemplateResult>.Ok(new SaveTemplateResult(tpl.Id, tpl.Code));
    }

    /// <summary>每次保存生成一份完整快照，便于回滚与审计</summary>
    private async Task WriteVersionAsync(
        ReportTemplate tpl, List<TemplateParameter> parameters, string? summary)
    {
        try
        {
            var lastVersion = await db.Db.Queryable<TemplateVersion>()
                .Where(v => v.TemplateId == tpl.Id)
                .OrderBy(v => v.Version, OrderByType.Desc)
                .Select(v => v.Version)
                .FirstAsync();

            var snapshot = System.Text.Json.JsonSerializer.Serialize(new
            {
                template = new
                {
                    tpl.Code, tpl.Name, tpl.DataSourceId, tpl.SqlContent, tpl.Description,
                    tpl.Category, OutputType = tpl.OutputType.ToString(), tpl.SheetConfigs,
                    tpl.ChartConfig, tpl.TimeoutSeconds, tpl.MaxRows, tpl.CacheSeconds,
                    tpl.PagingMode, tpl.IsPublic
                },
                parameters = parameters.Select(p => new
                {
                    p.ParamName, ParamType = p.ParamType.ToString(), SourceType = p.SourceType.ToString(),
                    p.DefaultValue, p.FixedValue, p.IsRequired, p.Description,
                    p.DisplayName, p.ControlType, p.OptionsJson, p.OptionsSql, p.SortOrder
                })
            });

            await db.InsertAsync(new TemplateVersion
            {
                TenantId = tpl.TenantId, TemplateId = tpl.Id, Version = lastVersion + 1,
                Snapshot = snapshot,
                ChangeSummary = string.IsNullOrWhiteSpace(summary) ? "保存模板" : summary,
                CreatedBy = user.Id, CreatedAt = DateTime.UtcNow
            });
        }
        catch { /* 快照失败不影响保存 */ }
    }
}

public class DeleteTemplateHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<DeleteTemplateCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(DeleteTemplateCommand cmd, CancellationToken ct)
    {
        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == cmd.Id && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse.Fail("模板不存在", "NOT_FOUND");

        // 执行日志对模板有外键，删除模板前先清理它的历史日志，否则会触发 500
        await db.Db.Ado.ExecuteCommandAsync(
            "delete from report_execution_logs where template_id = @id", new { id = cmd.Id });
        await db.DeleteWhereAsync<TemplateParameter>(p => p.TemplateId == cmd.Id);
        await db.DeleteWhereAsync<ReportTemplate>(t => t.Id == cmd.Id && t.TenantId == tenant.TenantId);
        return ApiResponse.Ok();
    }
}

public class GetTemplateListHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetTemplateListQuery, ApiResponse<PagedResponse<TemplateListItem>>>
{
    public async Task<ApiResponse<PagedResponse<TemplateListItem>>> Handle(GetTemplateListQuery q, CancellationToken ct)
    {
        var total = await db.Db.Queryable<ReportTemplate>()
            .Where(t => t.TenantId == tenant.TenantId)
            .WhereIF(!string.IsNullOrEmpty(q.Keyword), t => t.Name.Contains(q.Keyword!) || t.Code.Contains(q.Keyword!))
            .WhereIF(q.DataSourceId.HasValue, t => t.DataSourceId == q.DataSourceId.Value)
            .WhereIF(!string.IsNullOrEmpty(q.Category), t => t.Category == q.Category)
            .CountAsync();

        var list = await db.Db.Queryable<ReportTemplate>()
            .Where(t => t.TenantId == tenant.TenantId)
            .WhereIF(!string.IsNullOrEmpty(q.Keyword), t => t.Name.Contains(q.Keyword!) || t.Code.Contains(q.Keyword!))
            .WhereIF(q.DataSourceId.HasValue, t => t.DataSourceId == q.DataSourceId.Value)
            .WhereIF(!string.IsNullOrEmpty(q.Category), t => t.Category == q.Category)
            .OrderByDescending(t => t.UpdatedAt)
            .Skip((q.PageIndex - 1) * q.PageSize).Take(q.PageSize)
            .ToListAsync();

        // 批量查数据源名和参数数
        var dsIds = list.Select(t => t.DataSourceId).Distinct().ToList();
        var dsMap = dsIds.Count > 0
            ? (await db.Db.Queryable<Domain.Entities.DataSource>().Where(d => dsIds.Contains(d.Id)).ToListAsync())
              .ToDictionary(d => d.Id, d => d.Name)
            : new Dictionary<int, string>();

        var tplIds = list.Select(t => t.Id).ToList();
        var paramCounts = tplIds.Count > 0
            ? (await db.Db.Queryable<TemplateParameter>().Where(p => tplIds.Contains(p.TemplateId)).ToListAsync())
              .GroupBy(p => p.TemplateId).ToDictionary(g => g.Key, g => g.Count())
            : new Dictionary<int, int>();

        var items = list.Select(t => new TemplateListItem(
            t.Id, t.Code, t.Name, t.DataSourceId,
            dsMap.GetValueOrDefault(t.DataSourceId, ""),
            t.Category, t.OutputType,
            paramCounts.GetValueOrDefault(t.Id, 0),
            t.IsAiGenerated, t.IsActive, t.UpdatedAt,
            t.IsPublic, t.CacheSeconds)).ToList();

        return ApiResponse<PagedResponse<TemplateListItem>>.Ok(
            new PagedResponse<TemplateListItem>(items, total, q.PageIndex, q.PageSize,
                (int)Math.Ceiling((double)total / q.PageSize)), total);
    }
}

public class GetTemplateDetailHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetTemplateDetailQuery, ApiResponse<TemplateDetail>>
{
    public async Task<ApiResponse<TemplateDetail>> Handle(GetTemplateDetailQuery q, CancellationToken ct)
    {
        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == q.Id && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse<TemplateDetail>.Fail("模板不存在", "NOT_FOUND");

        var ds = await db.Db.Queryable<Domain.Entities.DataSource>().FirstAsync(d => d.Id == tpl.DataSourceId);
        var parameters = await db.Db.Queryable<TemplateParameter>()
            .Where(p => p.TemplateId == tpl.Id).OrderBy(p => p.SortOrder).ToListAsync();

        var pDetails = parameters.Select(p => new ParameterDetail(
            p.Id, p.ParamName, p.ParamType, p.DefaultValue, p.IsRequired,
            p.SourceType, p.FixedValue, p.Description,
            p.DisplayName, p.ControlType, p.OptionsJson, p.OptionsSql)).ToList();

        return ApiResponse<TemplateDetail>.Ok(new TemplateDetail(
            tpl.Id, tpl.Code, tpl.Name, tpl.DataSourceId, ds?.Name ?? "",
            tpl.SqlContent, tpl.Description, tpl.Category, tpl.OutputType,
            tpl.SheetConfigs, pDetails, tpl.CreatedAt, tpl.UpdatedAt,
            tpl.ChartConfig, tpl.TimeoutSeconds, tpl.MaxRows,
            tpl.CacheSeconds, tpl.PagingMode, tpl.IsPublic));
    }
}

public class PreviewSqlHandler(IReportDbContext db, ICurrentTenant tenant, IDatasourceFactory factory)
    : IRequestHandler<PreviewSqlCommand, ApiResponse<SqlPreviewResult>>
{
    public async Task<ApiResponse<SqlPreviewResult>> Handle(PreviewSqlCommand cmd, CancellationToken ct)
    {
        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == cmd.DataSourceId && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse<SqlPreviewResult>.Fail("数据源不存在", "NOT_FOUND");

        // 只读校验：注释、字符串里的关键字不会误判，同时禁止多语句与任何 DML/DDL
        var sqlError = Security.SqlGuard.Validate(cmd.Sql);
        if (sqlError != null)
            return ApiResponse<SqlPreviewResult>.Fail(sqlError, "SQL_NOT_ALLOWED");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);

            // 前端会把参数类型带上来（如 guid 参数对应 uuid 列），必须按类型绑定，
            // 否则全部按 text 传参会报 "operator does not exist: uuid = text"
            var typeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (cmd.ParameterTypes != null)
                foreach (var kv in cmd.ParameterTypes)
                    typeMap[kv.Key.TrimStart('@', ':')] = kv.Value;

            var parameters = (cmd.Parameters ?? new Dictionary<string, object?>())
                .Select(p =>
                {
                    var pname = p.Key.TrimStart('@', ':');
                    typeMap.TryGetValue(pname, out var typeName);
                    return new SqlParam(p.Key, ReportRunner.ConvertByTypeName(p.Value, typeName));
                }).ToList();

            // SQL 中的 @参数必须都有值，否则 PostgreSQL 会把 @ 当运算符、报“列不存在”这类难懂的错
            var provided = parameters.Select(p => p.Name.TrimStart('@', ':'))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = System.Text.RegularExpressions.Regex
                .Matches(cmd.Sql, @"(?<![@\w])@([A-Za-z_][A-Za-z0-9_]*)")
                .Select(m => m.Groups[1].Value)
                .Where(n => !provided.Contains(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (missing.Count > 0)
                return ApiResponse<SqlPreviewResult>.Fail(
                    $"参数 {string.Join("、", missing.Select(x => "@" + x))} 没有值，请先在「参数」里填写默认值",
                    "PARAM_MISSING");

            var rows = await conn.QueryAsync(cmd.Sql, parameters);
            sw.Stop();

            var limited = rows.Take(cmd.MaxRows).ToList();
            var columns = rows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();

            return ApiResponse<SqlPreviewResult>.Ok(
                new SqlPreviewResult(columns, limited, rows.Count, (int)sw.ElapsedMilliseconds));
        }
        catch (Exception ex)
        {
            sw.Stop();
            return ApiResponse<SqlPreviewResult>.Fail($"SQL 执行失败: {ex.Message}", "SQL_ERROR");
        }
    }
}
