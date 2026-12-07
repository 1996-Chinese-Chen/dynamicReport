using System.Text.Json;
using System.Text.RegularExpressions;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Report;

/// <summary>导出效果预览：按当前（未保存的）SQL 与 Sheet 配置返回结构化内容，供前端渲染成 Excel 样式</summary>
public record PreviewExportCommand(
    int DataSourceId,
    string SqlContent,
    string? SheetConfigs = null,
    string? TemplateName = null,
    Dictionary<string, object?>? Parameters = null,
    int MaxRows = 50,
    Dictionary<string, string>? ParameterTypes = null
) : IRequest<ApiResponse<ExportPreviewResult>>;

public record ExportPreviewResult(List<ExportSheetPreview> Sheets);

public record ExportSheetPreview(
    string Name, string? Title, string? SubTitle,
    List<ExportColumnPreview> Columns,
    List<Dictionary<string, object?>> Rows,
    int TotalRows, List<string> Footers,
    string? SummaryLabel = null,
    int SummaryLabelColumn = 0,
    List<ExportSummaryCell>? Summary = null);

public record ExportColumnPreview(string Field, string Label);

public record ExportSummaryCell(string Field, string Text);

public class PreviewExportHandler(
    IReportDbContext db, ICurrentTenant tenant, ICurrentUser user, IDatasourceFactory factory)
    : IRequestHandler<PreviewExportCommand, ApiResponse<ExportPreviewResult>>
{
    public async Task<ApiResponse<ExportPreviewResult>> Handle(PreviewExportCommand cmd, CancellationToken ct)
    {
        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == cmd.DataSourceId && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse<ExportPreviewResult>.Fail("数据源不存在", "DATASOURCE_NOT_FOUND");

        var sqlGuardError = Security.SqlGuard.Validate(cmd.SqlContent)
                            ?? Security.SqlGuard.ValidateSheetConfigs(cmd.SheetConfigs);
        if (sqlGuardError != null)
            return ApiResponse<ExportPreviewResult>.Fail(sqlGuardError, "SQL_NOT_ALLOWED");

        var parameters = new List<SqlParam>();
        if (cmd.Parameters != null)
        {
            var typeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (cmd.ParameterTypes != null)
                foreach (var kv in cmd.ParameterTypes)
                    typeMap[kv.Key.TrimStart('@', ':')] = kv.Value;

            foreach (var kv in cmd.Parameters)
            {
                var pname = kv.Key.TrimStart('@', ':');
                typeMap.TryGetValue(pname, out var typeName);
                parameters.Add(new SqlParam(pname, ReportRunner.ConvertByTypeName(kv.Value, typeName)));
            }
        }

        var ctx = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["user"] = user.DisplayName ?? user.Username,
            ["email"] = user.Email,
            ["date"] = DateTime.Now,
            ["template"] = cmd.TemplateName ?? ""
        };
        foreach (var p in parameters) ctx[p.Name] = p.Value;

        // 字段注释 → 中文列头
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

        var specs = ParseSheets(cmd.SheetConfigs, cmd.TemplateName ?? "报表");
        var result = new List<ExportSheetPreview>();

        foreach (var spec in specs)
        {
            List<string> cols;
            List<Dictionary<string, object?>> rows;
            Dictionary<string, object?>? meta = null;

            try
            {
                using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);
                var sql = string.IsNullOrWhiteSpace(spec.Sql) ? cmd.SqlContent : spec.Sql!;
                rows = await conn.QueryAsync(sql, parameters);
                cols = rows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();

                if (!string.IsNullOrWhiteSpace(spec.MetaSql))
                    meta = (await conn.QueryAsync(spec.MetaSql!, parameters)).FirstOrDefault();

                // 主 SQL 未返回任何行时也尽量从元数据推断列（预览表头不至于空白）
                if (cols.Count == 0 && spec.Columns.Count > 0)
                    cols = spec.Columns.Select(c => c.Field).ToList();
            }
            catch (Exception ex)
            {
                return ApiResponse<ExportPreviewResult>.Fail(
                    $"Sheet「{spec.Name}」SQL 执行失败: {ex.Message}", "SHEET_SQL_ERROR");
            }

            var firstRow = rows.FirstOrDefault();
            var previewCols = cols.Select(f =>
            {
                var manual = spec.Columns.FirstOrDefault(c =>
                    string.Equals(c.Field, f, StringComparison.OrdinalIgnoreCase));
                var label = !string.IsNullOrWhiteSpace(manual.Title) ? manual.Title!
                    : labels.TryGetValue(f, out var lb) && !string.IsNullOrWhiteSpace(lb) ? lb
                    : f;
                return new ExportColumnPreview(f, label);
            }).ToList();

            // Sheet 名允许占位符（如 {school_name}-{param.startDate}），预览时同样解析出真实页签名
            var previewName = Resolve(spec.Name, meta, firstRow, ctx);
            if (string.IsNullOrWhiteSpace(previewName)) previewName = spec.Name;

            // 合计行：与导出一致，未配置合计方式时默认对第一列以外的数值列求和
            var summaryCells = new List<ExportSummaryCell>();
            var summaryLabelCol = 0;
            if (spec.ShowSummary && rows.Count > 0)
            {
                var anyConfigured = spec.Columns.Any(c => !string.IsNullOrWhiteSpace(c.Summary));
                var summaryKinds = new string?[cols.Count];
                for (var i = 0; i < cols.Count; i++)
                {
                    var col = spec.Columns.FirstOrDefault(c =>
                        string.Equals(c.Field, cols[i], StringComparison.OrdinalIgnoreCase));
                    var kind = NormalizeSummary(col.Summary);
                    if (kind == null && !anyConfigured && i > 0) kind = "sum";
                    summaryKinds[i] = kind;
                    if (kind == null) continue;

                    var value = ComputeSummary(rows, cols[i], kind, kind == "sum" && !anyConfigured);
                    if (value == null) continue;
                    var fmt = !string.IsNullOrWhiteSpace(col.Format) ? col.Format! : "0.##";
                    string text;
                    try { text = value.Value.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture); }
                    catch { text = value.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }
                    summaryCells.Add(new ExportSummaryCell(cols[i], text));
                }
                var firstFree = Array.FindIndex(summaryKinds, k => k == null);
                summaryLabelCol = firstFree >= 0 ? firstFree : 0;
            }

            result.Add(new ExportSheetPreview(
                previewName,
                Resolve(spec.Title, meta, firstRow, ctx),
                Resolve(spec.SubTitle, meta, firstRow, ctx),
                previewCols,
                rows.Take(Math.Clamp(cmd.MaxRows, 1, 200)).ToList(),
                rows.Count,
                spec.Footers.Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => Resolve(x, meta, firstRow, ctx)).ToList(),
                spec.ShowSummary ? spec.SummaryLabel : null,
                summaryLabelCol,
                summaryCells));
        }

        return ApiResponse<ExportPreviewResult>.Ok(new ExportPreviewResult(result));
    }

    // ================= 配置与占位符解析 =================

    private sealed class SheetDef
    {
        public string Name { get; set; } = "Sheet1";
        public string? Title { get; set; }
        public string? SubTitle { get; set; }
        public string? Sql { get; set; }
        public string? MetaSql { get; set; }
        public List<string> Footers { get; set; } = new();
        public List<(string Field, string? Title, string? Summary, string? Format)> Columns { get; set; } = new();
        public bool ShowSummary { get; set; }
        public string SummaryLabel { get; set; } = "合计";
    }

    private static List<SheetDef> ParseSheets(string? json, string templateName)
    {
        var list = new List<SheetDef>();
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("sheets", out var sheets) &&
                    sheets.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in sheets.EnumerateArray())
                    {
                        var def = new SheetDef
                        {
                            Name = Str(s, "name") ?? templateName,
                            Title = Str(s, "title") ?? templateName,
                            SubTitle = Str(s, "subTitleTemplate") ?? "导出时间：{date}　模板：{template}",
                            Sql = Str(s, "sql"),
                            MetaSql = Str(s, "metaSql"),
                            ShowSummary = s.TryGetProperty("showSummary", out var ss) && ss.ValueKind == JsonValueKind.True,
                            SummaryLabel = Str(s, "summaryLabel") is { Length: > 0 } sl ? sl : "合计"
                        };
                        if (s.TryGetProperty("footers", out var fs) && fs.ValueKind == JsonValueKind.Array)
                            def.Footers = fs.EnumerateArray()
                                .Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList();
                        if (s.TryGetProperty("columns", out var cs) && cs.ValueKind == JsonValueKind.Array)
                            def.Columns = cs.EnumerateArray()
                                .Select(x => (Str(x, "field") ?? "", Str(x, "title"), Str(x, "summary"), Str(x, "format")))
                                .Where(x => x.Item1.Length > 0).ToList();
                        list.Add(def);
                    }
                }
            }
            catch { /* 配置不合法时回落到默认单 Sheet */ }
        }

        if (list.Count == 0)
        {
            list.Add(new SheetDef
            {
                Name = templateName,
                Title = templateName,
                SubTitle = "导出时间：{date}　模板：{template}"
            });
        }
        return list;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? NormalizeSummary(string? summary) => summary?.Trim().ToLowerInvariant() switch
    {
        "sum" => "sum",
        "avg" or "average" => "avg",
        "count" => "count",
        _ => null
    };

    /// <summary>预览用的合计：sum / avg / count（文本、日期列不参与求和）</summary>
    private static decimal? ComputeSummary(List<Dictionary<string, object?>> rows, string field, string kind, bool numericOnly)
    {
        decimal sum = 0;
        var count = 0;
        foreach (var row in rows)
        {
            if (!row.TryGetValue(field, out var v) || v is null or DBNull) continue;
            if (numericOnly && v is not (byte or sbyte or short or ushort or int or uint or long or ulong
                or float or double or decimal))
                continue;
            if (!decimal.TryParse(Convert.ToString(v), System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out var d)) continue;
            sum += d;
            count++;
        }
        return kind switch
        {
            "count" => count,
            "avg" => count > 0 ? sum / count : null,
            _ => count > 0 ? sum : null
        };
    }

    private static string Resolve(string? text, Dictionary<string, object?>? meta,
        Dictionary<string, object?>? firstRow, Dictionary<string, object?> ctx)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";

        static string Format(object? v) => v switch
        {
            null or DBNull => "",
            DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss"),
            DateOnly d => d.ToString("yyyy-MM-dd"),
            _ => v.ToString() ?? ""
        };

        string FromCtx(string key)
        {
            if (string.Equals(key, "date", StringComparison.OrdinalIgnoreCase))
                return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            return ctx.TryGetValue(key, out var v) ? Format(v) : "";
        }

        static string FromRow(string key, Dictionary<string, object?>? dict) =>
            dict != null && dict.TryGetValue(key, out var v) ? Format(v) : "";

        var s = text;
        s = Regex.Replace(s, @"\{param[:.]([A-Za-z0-9_]+)\}", m => FromCtx(m.Groups[1].Value));
        s = Regex.Replace(s, @"\{meta\.([A-Za-z0-9_]+)\}", m => FromRow(m.Groups[1].Value, meta));
        s = Regex.Replace(s, @"\{row\.([A-Za-z0-9_]+)\}", m => FromRow(m.Groups[1].Value, firstRow));
        s = Regex.Replace(s, @"\{([A-Za-z0-9_]+)\}", m =>
        {
            var key = m.Groups[1].Value;
            var mv = FromRow(key, meta);
            if (mv.Length > 0) return mv;
            var rv = FromRow(key, firstRow);
            if (rv.Length > 0) return rv;
            var cv = FromCtx(key);
            return cv.Length > 0 ? cv : m.Value;
        });
        return s;
    }
}
