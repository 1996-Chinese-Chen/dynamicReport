using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DynamicReport.Application.Commands.Template;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;

namespace DynamicReport.Application.Commands.Report;

/// <summary>一次报表执行的入参（管理端运行、分享链接、定时任务共用）</summary>
public record ReportRunOptions(
    int TemplateId, int TenantId,
    Dictionary<string, object?>? Parameters = null,
    int PageSize = 0, int PageIndex = 1,
    string OutputFormat = "Json",
    bool ForceRefresh = false,
    int? UserId = null, string? UserName = null, string? UserEmail = null);

public record ReportRunResult(
    int TemplateId, string TemplateCode, string TemplateName, int ExecutionTimeMs,
    List<string> Columns, List<Dictionary<string, object?>> Rows,
    int TotalCount, bool Paginated, int? PageCount,
    string? DownloadUrl, bool CacheHit, bool Truncated, string? ChartConfig);

/// <summary>报表执行内核：参数解析、超时/行数保护、服务端分页、结果缓存、导出</summary>
public interface IReportRunner
{
    Task<ApiResponse<ReportRunResult>> RunAsync(ReportRunOptions options, CancellationToken ct = default);
}

public class ReportRunner(
    IReportDbContext db, IDatasourceFactory factory, ICacheService cache, IReportExporter exporter)
    : IReportRunner
{
    /// <summary>缓存里的完整结果（只缓存取全量的场景，避免把某一页当全量）</summary>
    private sealed class CachedReport
    {
        public List<string> Columns { get; set; } = new();
        public List<Dictionary<string, object?>> Rows { get; set; } = new();
        public int Total { get; set; }
        public bool Truncated { get; set; }
        public int ExecutionMs { get; set; }
        public DateTime CachedAt { get; set; }
    }

    public async Task<ApiResponse<ReportRunResult>> RunAsync(ReportRunOptions opt, CancellationToken ct = default)
    {
        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == opt.TemplateId && t.TenantId == opt.TenantId && t.IsActive);
        if (tpl == null) return Fail("模板不存在或已停用", "TEMPLATE_NOT_FOUND");

        // 执行前再校验一次只读：覆盖分享链接、定时任务、API Key 等所有入口
        var sqlGuardError = Security.SqlGuard.Validate(tpl.SqlContent)
                            ?? Security.SqlGuard.ValidateSheetConfigs(tpl.SheetConfigs);
        if (sqlGuardError != null) return Fail(sqlGuardError, "SQL_NOT_ALLOWED");

        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == tpl.DataSourceId && d.TenantId == opt.TenantId);
        if (ds == null) return Fail("数据源不存在", "DATASOURCE_NOT_FOUND");

        var paramDefs = db.Db.Queryable<TemplateParameter>()
            .Where(p => p.TemplateId == tpl.Id).OrderBy(p => p.SortOrder).ToList();

        // SQL 里用了 @xxx 但没有参数定义时，提前给出可操作的提示
        var definedNames = paramDefs.Select(p => p.ParamName.TrimStart('@'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = SqlParamExtractor.Extract(tpl.SqlContent)
            .Where(n => !definedNames.Contains(n)).ToList();
        if (missing.Count > 0)
            return Fail($"模板 SQL 中使用了未定义的参数 {string.Join("、", missing.Select(n => "@" + n))}，" +
                        "请到模板编辑页点击「同步参数」并保存后再执行", "PARAM_NOT_DEFINED");

        var resolved = ResolveParameters(paramDefs, opt);
        var (sql, sqlParams) = BuildQuery(tpl.SqlContent, paramDefs, resolved);

        var isExport = opt.OutputFormat.Equals("Excel", StringComparison.OrdinalIgnoreCase) ||
                       opt.OutputFormat.Equals("Csv", StringComparison.OrdinalIgnoreCase);

        // SQL Server / Oracle 不允许把 WITH 语句放进派生表，这类模板回退为内存分页
        var cteCannotWrap = ds.DbType is Domain.Enums.DbType.SqlServer or Domain.Enums.DbType.Oracle &&
                            TrimSql(sql).StartsWith("WITH", StringComparison.OrdinalIgnoreCase);
        var serverPaging = !isExport && opt.PageSize > 0 && !cteCannotWrap &&
                           string.Equals(tpl.PagingMode, "Server", StringComparison.OrdinalIgnoreCase);

        // ---------- 结果缓存 ----------
        var cacheKey = BuildCacheKey(opt.TenantId, tpl, sqlParams);
        var ttl = TimeSpan.FromSeconds(Math.Clamp(tpl.CacheSeconds, 0, 86400));
        if (tpl.CacheSeconds > 0 && !opt.ForceRefresh && !serverPaging && !isExport)
        {
            var cached = SafeCacheGet(cacheKey);
            if (cached != null)
                return Ok(tpl, cached.Columns, Slice(cached.Rows, opt, cached.Total),
                    cached.Total, opt.PageSize, cached.ExecutionMs, null, true, cached.Truncated);
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        List<Dictionary<string, object?>> rows;
        List<string> columns;
        var total = 0;
        var truncated = false;
        int? pageCount = null;

        try
        {
            using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);

            if (serverPaging)
            {
                var offset = Math.Max(0, (Math.Max(1, opt.PageIndex) - 1) * opt.PageSize);
                var count = await QueryCountAsync(conn, tpl, sql, sqlParams, ct);
                total = tpl.MaxRows > 0 ? Math.Min(count, tpl.MaxRows) : count;
                truncated = tpl.MaxRows > 0 && count > tpl.MaxRows;

                if (tpl.MaxRows > 0 && offset >= tpl.MaxRows)
                {
                    rows = new List<Dictionary<string, object?>>();
                    columns = new List<string>();
                }
                else
                {
                    // 本页最多还能取多少行：服务端分页也必须受 maxRows 约束，
                    // 否则 total 显示被截断、但页面仍返回整页数据
                    var limit = opt.PageSize;
                    if (tpl.MaxRows > 0)
                        limit = Math.Min(limit, tpl.MaxRows - offset);
                    if (limit <= 0)
                    {
                        rows = new List<Dictionary<string, object?>>();
                        columns = new List<string>();
                    }
                    else
                    {
                        var pageSql = BuildPageSql(sql, ds.DbType);
                        var pageParams = new List<SqlParam>(sqlParams);
                        pageParams.Add(new SqlParam("__dr_limit", limit));
                        pageParams.Add(new SqlParam("__dr_offset", offset));
                        if (ds.DbType == Domain.Enums.DbType.Oracle)
                            pageParams.Add(new SqlParam("__dr_end", offset + limit));

                        var page = await conn.QueryResultAsync(pageSql, pageParams, limit,
                            tpl.TimeoutSeconds, ct);
                        rows = page.Rows;
                        columns = rows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();
                    }
                }
                pageCount = (int)Math.Ceiling((double)total / opt.PageSize);
            }
            else
            {
                var q = await conn.QueryResultAsync(sql, sqlParams, tpl.MaxRows, tpl.TimeoutSeconds, ct);
                rows = q.Rows;
                truncated = q.Truncated;
                total = rows.Count;
                columns = rows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();

                if (tpl.CacheSeconds > 0 && !isExport)
                {
                    SafeCacheSet(cacheKey, new CachedReport
                    {
                        Columns = columns, Rows = rows, Total = total,
                        Truncated = truncated, ExecutionMs = (int)sw.ElapsedMilliseconds,
                        CachedAt = DateTime.UtcNow
                    }, ttl);
                }
            }
        }
        catch (OperationCanceledException)
        {
            return Fail("查询已取消", "SQL_CANCELLED");
        }
        catch (Exception ex)
        {
            // 数据库驱动常把真正的 SQL 报错包在内层异常里，这里把整条链都展示出来
            var message = FlattenException(ex);
            var timeout = message.Contains("timeout", StringComparison.OrdinalIgnoreCase) ||
                          message.Contains("超时", StringComparison.Ordinal) ||
                          message.Contains("cancel", StringComparison.OrdinalIgnoreCase);
            return Fail(timeout
                ? $"查询超时（模板限制 {tpl.TimeoutSeconds} 秒），请缩小时间范围、增加过滤条件，或调大模板超时时间。原始信息：{message}"
                : $"SQL 执行失败: {message}", timeout ? "SQL_TIMEOUT" : "SQL_ERROR");
        }

        sw.Stop();
        var execMs = (int)sw.ElapsedMilliseconds;

        string? downloadUrl = null;
        if (isExport)
        {
            try
            {
                downloadUrl = await ExportAsync(tpl, ds, opt, sqlParams, rows, columns);
            }
            catch (Exception ex)
            {
                return Fail($"导出失败: {ex.Message}", "EXPORT_ERROR");
            }
        }

        // 服务端分页时 rows 已经是当前页，不能再做一次内存切片
        var pageRows = serverPaging ? rows : (isExport ? rows : Slice(rows, opt, total));
        return Ok(tpl, columns, pageRows, total, isExport ? 0 : opt.PageSize, execMs,
            downloadUrl, false, truncated, pageCount);
    }

    // ================= 参数解析 =================

    private sealed record ResolvedParam(TemplateParameter Def, List<object?> Values);

    private static List<ResolvedParam> ResolveParameters(
        List<TemplateParameter> defs, ReportRunOptions opt)
    {
        var result = new List<ResolvedParam>();
        foreach (var def in defs)
        {
            var key = def.ParamName.TrimStart('@');
            var raw = def.SourceType switch
            {
                ParameterSource.Fixed => (object?)def.FixedValue,
                ParameterSource.Context => ResolveContextParam(def.ParamName, opt),
                _ => LookupExternal(opt.Parameters, key, def.ParamName) ?? def.DefaultValue
            };

            if (IsMulti(def))
            {
                var list = ParseMultiValue(raw);
                if (list.Count == 0) list.Add(null);
                result.Add(new ResolvedParam(def, list.Select(v => ConvertValue(v, def.ParamType)).ToList()));
            }
            else
            {
                result.Add(new ResolvedParam(def, new List<object?> { ConvertValue(raw, def.ParamType) }));
            }
        }
        return result;
    }

    private static object? LookupExternal(Dictionary<string, object?>? ext, string key, string rawName)
    {
        if (ext == null) return null;
        if (ext.TryGetValue(key, out var v) && v != null) return v;
        if (ext.TryGetValue(rawName, out v) && v != null) return v;
        return null;
    }

    private static bool IsMulti(TemplateParameter def) =>
        string.Equals(def.ControlType, "multi", StringComparison.OrdinalIgnoreCase);

    /// <summary>多选值：JSON 数组 / 逗号分隔字符串 / 单值都支持</summary>
    private static List<object?> ParseMultiValue(object? raw)
    {
        var list = new List<object?>();
        if (raw == null) return list;

        if (raw is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in je.EnumerateArray())
                {
                    list.Add(item.ValueKind switch
                    {
                        JsonValueKind.String => item.GetString(),
                        JsonValueKind.Number => item.TryGetInt64(out var l) ? l : item.GetDecimal(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => item.GetRawText()
                    });
                }
                return list;
            }
            raw = je.ValueKind == JsonValueKind.String ? je.GetString() : je.GetRawText();
        }

        if (raw is System.Collections.IEnumerable en and not string)
        {
            foreach (var item in en) list.Add(item);
            return list;
        }

        var s = raw.ToString();
        if (string.IsNullOrWhiteSpace(s)) return list;
        list.AddRange(s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Cast<object?>());
        return list;
    }

    /// <summary>把多选参数的 @p 展开为 (@p__0,@p__1)，其余参数原样保留</summary>
    private static List<SqlParam> ExpandMulti(
        List<ResolvedParam> resolved, Dictionary<string, List<object?>> multi)
    {
        var list = new List<SqlParam>();
        foreach (var rp in resolved)
        {
            var name = rp.Def.ParamName.TrimStart('@');
            var clrType = ClrTypeOf(rp.Def.ParamType);
            if (IsMulti(rp.Def))
            {
                for (var i = 0; i < rp.Values.Count; i++)
                    list.Add(new SqlParam($"{name}__{i}", rp.Values[i], clrType));
                multi[name] = rp.Values;
            }
            else
            {
                list.Add(new SqlParam(name, rp.Values.FirstOrDefault(), clrType));
            }
        }
        return list;
    }

    /// <summary>生成最终 SQL 与参数：多选参数展开为 IN 列表，其余参数一一绑定</summary>
    private static (string Sql, List<SqlParam> Parameters) BuildQuery(
        string sql, List<TemplateParameter> defs, List<ResolvedParam> resolved)
    {
        var multi = new Dictionary<string, List<object?>>(StringComparer.OrdinalIgnoreCase);
        var parameters = ExpandMulti(resolved, multi);
        var multiDefs = defs.Where(IsMulti)
            .Select(d => d.ParamName.TrimStart('@'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (multiDefs.Count == 0) return (sql, parameters);

        var rewritten = SqlParamExtractor.RewriteParameters(sql, name =>
        {
            if (!multiDefs.Contains(name)) return "@" + name;
            // 多选用于 IN (@p)：展开成 @p__0,@p__1（外层括号由 SQL 里的 IN (...) 提供）
            var values = multi.TryGetValue(name, out var v) ? v : new List<object?> { null };
            return string.Join(",", values.Select((_, i) => $"@{name}__{i}"));
        });
        return (rewritten, parameters);
    }

    private static object? ResolveContextParam(string paramName, ReportRunOptions opt) =>
        paramName.ToLowerInvariant() switch
        {
            "@currentdate" or "@today" => DateTime.Today,
            "@currentdatetime" or "@now" => DateTime.Now,
            "@currentuserid" or "@userid" => opt.UserId,
            "@currentusername" or "@username" => opt.UserName,
            "@currentuseremail" or "@useremail" => opt.UserEmail,
            "@tenantid" => opt.TenantId,
            _ => null
        };

    private static Type ClrTypeOf(ParameterType type) => type switch
    {
        ParameterType.Int => typeof(int),
        ParameterType.Long => typeof(long),
        ParameterType.Decimal => typeof(decimal),
        ParameterType.DateTime => typeof(DateTime),
        ParameterType.DateOnly => typeof(DateTime),
        ParameterType.Bool => typeof(bool),
        ParameterType.Guid => typeof(Guid),
        _ => typeof(string)
    };

    internal static object? ConvertValue(object? value, ParameterType type)
    {
        if (value == null) return null;
        // 从 HTTP 反序列化来的 Dictionary<string, object?> 值都是 JsonElement，先还原成 CLR 基础类型，
        // 否则 Convert.ToInt32/ToDecimal 会抛异常并回退成文本，PostgreSQL 报 uuid = text / integer = text
        if (value is System.Text.Json.JsonElement je)
        {
            value = je.ValueKind switch
            {
                System.Text.Json.JsonValueKind.String => je.GetString(),
                System.Text.Json.JsonValueKind.Number =>
                    je.TryGetInt64(out var l) ? l
                    : je.TryGetDecimal(out var d) ? d
                    : (object?)je.GetDouble(),
                System.Text.Json.JsonValueKind.True => true,
                System.Text.Json.JsonValueKind.False => false,
                System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined => null,
                _ => je.ToString()
            };
            if (value == null) return null;
        }
        try
        {
            return type switch
            {
                ParameterType.Int => Convert.ToInt32(value),
                ParameterType.Long => Convert.ToInt64(value),
                ParameterType.Decimal => Convert.ToDecimal(value),
                ParameterType.DateTime => Convert.ToDateTime(value),
                ParameterType.DateOnly => ToDate(value),
                ParameterType.Bool => Convert.ToBoolean(value),
                ParameterType.Guid => Guid.Parse(value.ToString()!),
                _ => value.ToString()
            };
        }
        catch { return value; }
    }

    /// <summary>
    /// 按参数类型名（Guid / Int / 7 / "DateOnly" 等）转换预览参数。
    /// 预览接口没有模板定义，只能靠前端把参数类型带上来；未知类型时原样返回。
    /// </summary>
    internal static object? ConvertByTypeName(object? value, string? typeName)
    {
        if (value == null || string.IsNullOrWhiteSpace(typeName)) return value;
        var s = typeName.Trim();
        ParameterType type;
        if (!Enum.TryParse(s, true, out type) || !Enum.IsDefined(typeof(ParameterType), type))
        {
            if (!int.TryParse(s, out var n) || !Enum.IsDefined(typeof(ParameterType), n))
                return value;
            type = (ParameterType)n;
        }
        return ConvertValue(value, type);
    }

    private static object ToDate(object value)
    {
        var dt = Convert.ToDateTime(value);
        // PostgreSQL 的 date 列用 DateTime 绑定也安全；避免 DateOnly 驱动兼容问题
        return dt.Date;
    }

    // ================= 分页 =================

    private static List<Dictionary<string, object?>> Slice(
        List<Dictionary<string, object?>> rows, ReportRunOptions opt, int total)
    {
        if (opt.PageSize <= 0) return rows;
        var skip = (Math.Max(1, opt.PageIndex) - 1) * opt.PageSize;
        if (skip >= rows.Count) return new List<Dictionary<string, object?>>();
        return rows.Skip(skip).Take(opt.PageSize).ToList();
    }

    private static async Task<int> QueryCountAsync(
        ISqlConnection conn, ReportTemplate tpl, string sql, List<SqlParam> parameters,
        CancellationToken ct)
    {
        var body = TrimSql(sql);
        // 以 WITH 开头的语句在 SQL Server / Oracle 里不能直接作为派生表，回退为全量查询计数
        if (body.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
        {
            var all = await conn.QueryResultAsync(sql, parameters, 0, tpl.TimeoutSeconds, ct);
            return all.Rows.Count;
        }

        var countSql = $"SELECT COUNT(*) FROM ({body}) dr_count";
        var value = await conn.ExecuteScalarAsync(countSql, parameters, ct);
        return value == null ? 0 : Convert.ToInt32(value);
    }

    private static string BuildPageSql(string sql, Domain.Enums.DbType dbType)
    {
        var body = TrimSql(sql);
        return dbType switch
        {
            Domain.Enums.DbType.SqlServer =>
                $"SELECT * FROM ({body}) dr_page ORDER BY (SELECT NULL) OFFSET @__dr_offset ROWS FETCH NEXT @__dr_limit ROWS ONLY",
            Domain.Enums.DbType.Oracle =>
                $"SELECT * FROM (SELECT dr_page.*, ROWNUM dr_rn FROM ({body}) dr_page WHERE ROWNUM <= @__dr_end) WHERE dr_rn > @__dr_offset",
            _ => $"SELECT * FROM ({body}) dr_page LIMIT @__dr_limit OFFSET @__dr_offset"
        };
    }

    private static string TrimSql(string sql) => sql.Trim().TrimEnd(';').Trim();

    // ================= 缓存 =================

    private static string BuildCacheKey(int tenantId, ReportTemplate tpl, List<SqlParam> parameters)
    {
        var sb = new StringBuilder();
        foreach (var p in parameters.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append(p.Name).Append('=');
            sb.Append(p.Value switch
            {
                null => "null",
                DateTime dt => dt.ToString("O"),
                IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                _ => p.Value.ToString()
            });
            sb.Append(';');
        }
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        return $"report:run:{tenantId}:{tpl.Id}:{tpl.UpdatedAt.Ticks}:{tpl.CacheVersion}:{hash[..24]}";
    }

    private CachedReport? SafeCacheGet(string key)
    {
        try { return cache.Get<CachedReport>(key); } catch { return null; }
    }

    private void SafeCacheSet(string key, CachedReport value, TimeSpan ttl)
    {
        try { cache.Set(key, value, ttl); } catch { /* 缓存失败不影响报表 */ }
    }

    // ================= 导出 =================

    private async Task<string> ExportAsync(
        ReportTemplate tpl, Domain.Entities.DataSource ds, ReportRunOptions opt,
        List<SqlParam> parameters, List<Dictionary<string, object?>> allRows, List<string> columns)
    {
        var sheetDatas = new List<SheetData>();
        var sheetDefs = ParseSheetDefs(tpl.SheetConfigs);

        if (sheetDefs.Count == 0)
        {
            sheetDatas.Add(new SheetData(tpl.Code, columns, allRows));
        }
        else
        {
            foreach (var (sn, sheetSql, metaSql) in sheetDefs)
            {
                var sCols = columns;
                var sRows = allRows;
                Dictionary<string, object?>? meta = null;

                using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);
                if (!string.IsNullOrWhiteSpace(sheetSql) &&
                    !string.Equals(sheetSql.Trim(), tpl.SqlContent.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    var q = await conn.QueryResultAsync(sheetSql!, parameters, tpl.MaxRows, tpl.TimeoutSeconds);
                    sRows = q.Rows;
                    sCols = sRows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();
                }
                if (!string.IsNullOrWhiteSpace(metaSql))
                    meta = (await conn.QueryResultAsync(metaSql!, parameters, 1, tpl.TimeoutSeconds)).Rows.FirstOrDefault();

                sheetDatas.Add(new SheetData(sn, sCols, sRows, meta));
            }
        }

        var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var metas = db.Db.Queryable<DataSourceMetadata>()
                .Where(m => m.DataSourceId == ds.Id).ToList();
            foreach (var m in metas)
            {
                var col = m.ColumnName ?? "";
                if (!string.IsNullOrWhiteSpace(m.Description) && col.Length > 0 && !labels.ContainsKey(col))
                    labels[col] = m.Description!;
            }
        }
        catch { }

        var ctx = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["user"] = opt.UserName ?? "",
            ["email"] = opt.UserEmail ?? "",
            ["date"] = DateTime.Now,
            ["template"] = tpl.Name
        };
        foreach (var p in parameters) ctx[p.Name] = p.Value;

        return await exporter.ExportAsync(tpl, sheetDatas, labels, ctx, opt.OutputFormat);
    }

    private static List<(string Name, string? Sql, string? MetaSql)> ParseSheetDefs(string? json)
    {
        var list = new List<(string, string?, string?)>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("sheets", out var sheets) ||
                sheets.ValueKind != JsonValueKind.Array) return list;

            foreach (var s in sheets.EnumerateArray())
            {
                var name = s.TryGetProperty("name", out var n) ? n.GetString() : null;
                var sql = s.TryGetProperty("sql", out var q) && q.ValueKind == JsonValueKind.String
                    ? q.GetString() : null;
                var metaSql = s.TryGetProperty("metaSql", out var mq) && mq.ValueKind == JsonValueKind.String
                    ? mq.GetString() : null;
                list.Add((name ?? $"Sheet{list.Count + 1}", sql, metaSql));
            }
        }
        catch { }
        return list;
    }

    private static ApiResponse<ReportRunResult> Ok(
        ReportTemplate tpl, List<string> columns, List<Dictionary<string, object?>> rows,
        int total, int pageSize, int execMs, string? downloadUrl,
        bool cacheHit, bool truncated, int? pageCount = null)
    {
        var paginated = pageSize > 0;
        var pages = pageCount ?? (paginated
            ? (int)Math.Ceiling((double)total / pageSize)
            : (int?)null);

        return ApiResponse<ReportRunResult>.Ok(new ReportRunResult(
            tpl.Id, tpl.Code, tpl.Name, execMs, columns, rows, total,
            paginated, pages, downloadUrl, cacheHit, truncated, tpl.ChartConfig), total);
    }

    private static ApiResponse<ReportRunResult> Fail(string message, string code)
        => ApiResponse<ReportRunResult>.Fail(message, code);

    private static string FlattenException(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (!string.IsNullOrWhiteSpace(e.Message) &&
                !parts.Contains(e.Message, StringComparer.Ordinal))
                parts.Add(e.Message);
        }
        return string.Join(" | ", parts);
    }
}
