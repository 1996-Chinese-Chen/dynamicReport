using System.Text.Json;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using OfficeOpenXml;
using OfficeOpenXml.Drawing.Chart;
using OfficeOpenXml.Style;

namespace DynamicReport.Infrastructure.Export;

/// <summary>
/// Excel / CSV 报表导出
/// Excel 支持：多 Sheet、标题合并、表头样式、斑马纹、冻结窗格、列宽、数字/日期格式、页面设置、页脚页码
/// </summary>
public sealed class ReportExporter : IReportExporter
{
    static ReportExporter()
    {
        // EPPlus 8：使用非商业授权声明（商用请替换为商业 License Key）
        ExcelPackage.License.SetNonCommercialPersonal("DynamicReport");
    }

    public async Task<string> ExportAsync(
        ReportTemplate template,
        List<SheetData> sheets,
        Dictionary<string, string> columnLabels,
        Dictionary<string, object?> context,
        string format)
    {
        if (sheets.Count == 0)
            sheets.Add(new SheetData(template.Code, new List<string>(), new List<Dictionary<string, object?>>()));

        var first = sheets[0];
        var columns = first.Columns.Count > 0
            ? first.Columns
            : first.Rows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();

        // 导出文件放在 wwwroot 之外，避免被直接猜地址下载；统一走 /api/reports/download 鉴权下载
        var dir = Path.Combine(Directory.GetCurrentDirectory(), "exports");
        Directory.CreateDirectory(dir);

        var stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        // 导出文件名用报表名称（用户看到的名字），名称为空时退回模板编码
        var safeName = SafeFileName(string.IsNullOrWhiteSpace(template.Name) ? template.Code : template.Name);

        if (format.Equals("Csv", StringComparison.OrdinalIgnoreCase))
        {
            var csvName = $"{safeName}_{stamp}.csv";
            var csvPath = Path.Combine(dir, csvName);
            await File.WriteAllTextAsync(csvPath, BuildCsv(first.Rows, columns), System.Text.Encoding.UTF8);
            return $"/api/reports/download/{csvName}";
        }

        var xlsxName = $"{safeName}_{stamp}.xlsx";
        var xlsxPath = Path.Combine(dir, xlsxName);

        var spec = ParseSheetConfig(template, columns);
        var chartCfg = ParseChartConfig(template.ChartConfig);

        await Task.Run(() =>
        {
            using var package = new ExcelPackage();
            package.Workbook.Properties.Title = template.Name;
            package.Workbook.Properties.Subject = template.Description ?? template.Name;
            package.Workbook.Properties.Author = "Dynamic Report System";
            package.Workbook.Properties.Created = DateTime.Now;

            // 首张 Sheet 启用「按字段拆分」时，图表画在每个拆分出来的 Sheet 内；
            // 否则保持原行为：图表单独一页
            var dynamicSplit = !string.IsNullOrWhiteSpace(spec.Sheets[0].SplitByField);

            for (var i = 0; i < spec.Sheets.Count; i++)
            {
                var sheetSpec = spec.Sheets[i];
                // 按名称匹配数据（找不到则按顺序回退），支持每个 Sheet 独立 SQL
                var data = sheets.FirstOrDefault(s =>
                               string.Equals(s.Name, sheetSpec.Name, StringComparison.OrdinalIgnoreCase))
                           ?? sheets[Math.Min(i, sheets.Count - 1)];

                var chartForSheet = i == 0 && dynamicSplit ? chartCfg : null;
                if (!string.IsNullOrWhiteSpace(sheetSpec.SplitByField))
                    BuildSplitSheets(package, sheetSpec, template, data, columnLabels, context, chartForSheet);
                else
                    BuildSheet(package, sheetSpec, template, data, columnLabels, context, chartForSheet);
            }

            // 图表单独成页（引用首张 Sheet 的数据）；动态拆分时图表已随各 Sheet 输出
            if (chartCfg is not null && !dynamicSplit)
            {
                var firstSpec = spec.Sheets[0];
                var firstData = sheets.FirstOrDefault(s =>
                                    string.Equals(s.Name, firstSpec.Name, StringComparison.OrdinalIgnoreCase))
                                ?? sheets[0];
                BuildChartSheet(package, firstSpec, firstData, columns, chartCfg);
            }

            package.SaveAs(new FileInfo(xlsxPath));
        });

        return $"/api/reports/download/{xlsxName}";
    }

    // ================= 单个 Sheet 构建 =================

    private static void BuildSheet(
        ExcelPackage package,
        SheetSpec sheet,
        ReportTemplate template,
        SheetData data,
        Dictionary<string, string> labels,
        Dictionary<string, object?> ctx,
        ExcelChartConfig? chartCfg = null)
    {
        // Sheet 名同样支持占位符（如 {school_name}-{param.startDate}）：
        // 先按当前 Sheet 的数据与参数解析，再按 Excel 规则清洗/截断，最后去重
        var baseName = SafeSheetName(Resolve(sheet.Name, data, ctx));
        var sheetName = baseName;
        var dup = 1;
        while (package.Workbook.Worksheets.Any(w => w.Name == sheetName))
            sheetName = SafeSheetName($"{baseName}_{++dup}");

        var ws = package.Workbook.Worksheets.Add(sheetName);

        var rows = data.Rows;
        var columns = data.Columns.Count > 0
            ? data.Columns
            : rows.FirstOrDefault()?.Keys.ToList() ?? new List<string>();

        // 查询结果为空时用配置的列兜底：既避免表头循环越界，也能导出带中文表头的空表
        if (columns.Count == 0 && sheet.Columns.Count > 0)
            columns = sheet.Columns
                .Select(x => x.Field)
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .ToList();

        var colCount = Math.Max(columns.Count, 1);
        var curRow = 1;

        // ---- 标题行（合并，支持 {param.x} / {meta.x} / 首行字段）----
        if (sheet.ShowTitle && !string.IsNullOrWhiteSpace(sheet.Title))
        {
            ws.Cells[curRow, 1, curRow, colCount].Merge = true;
            ws.Cells[curRow, 1].Value = Resolve(sheet.Title, data, ctx);
            ws.Cells[curRow, 1, curRow, colCount].Style.Font.Size = sheet.TitleFontSize;
            ws.Cells[curRow, 1, curRow, colCount].Style.Font.Bold = true;
            ws.Cells[curRow, 1, curRow, colCount].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            ws.Cells[curRow, 1, curRow, colCount].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            ws.Row(curRow).Height = 28;
            curRow++;
        }

        // ---- 副标题（导出时间 / 用户 / 查询结果字段）----
        if (sheet.ShowSubTitle)
        {
            var sub = Resolve(sheet.SubTitleTemplate, data, ctx);
            ws.Cells[curRow, 1, curRow, colCount].Merge = true;
            ws.Cells[curRow, 1].Value = sub;
            ws.Cells[curRow, 1, curRow, colCount].Style.Font.Size = 9;
            ws.Cells[curRow, 1, curRow, colCount].Style.Font.Color.SetColor(System.Drawing.Color.Gray);
            ws.Cells[curRow, 1, curRow, colCount].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            curRow++;
        }

        var headerRow = curRow;

        // ---- 表头 ----
        for (var c = 0; c < columns.Count; c++)
        {
            var field = columns[c];
            var meta = sheet.Columns.FirstOrDefault(x =>
                string.Equals(x.Field, field, StringComparison.OrdinalIgnoreCase));

            var cell = ws.Cells[headerRow, c + 1];
            cell.Value = meta?.Title is { Length: > 0 } t ? t
                : labels.TryGetValue(field, out var label) && !string.IsNullOrWhiteSpace(label) ? label
                : field;

            var range = ws.Cells[headerRow, c + 1];
            range.Style.Font.Bold = true;
            range.Style.Font.Color.SetColor(sheet.HeaderFontColor);
            range.Style.Fill.PatternType = ExcelFillStyle.Solid;
            range.Style.Fill.BackgroundColor.SetColor(sheet.HeaderBackColor);
            range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            range.Style.Border.BorderAround(ExcelBorderStyle.Thin, System.Drawing.Color.FromArgb(200, 200, 200));
        }
        ws.Row(headerRow).Height = 22;

        // ---- 数据行（支持按分组列插入小计行） ----
        var dataStart = headerRow + 1;
        var r = dataStart;

        var groupField = columns.FirstOrDefault(c =>
            string.Equals(c, sheet.GroupBy, StringComparison.OrdinalIgnoreCase));
        var groupEnabled = sheet.GroupSubtotal && !string.IsNullOrWhiteSpace(groupField) && rows.Count > 0;

        // 小计是按「相邻相同值」分组的，导出前先按分组列做稳定排序（组内保持原顺序），
        // 否则 SQL 没有 ORDER BY 时同一种商品会被拆成多个小计，看起来像没生效
        if (groupEnabled)
        {
            rows = rows
                .OrderBy(row =>
                {
                    row.TryGetValue(groupField!, out var gv);
                    return gv is null or DBNull ? "\uFFFF" : Convert.ToString(gv) ?? "";
                }, StringComparer.CurrentCulture)
                .ToList();
        }

        var groupRows = new List<Dictionary<string, object?>>();
        object? lastGroup = null;
        var hasGroup = false;

        foreach (var row in rows)
        {
            if (groupEnabled)
            {
                var key = row.TryGetValue(groupField!, out var gv) ? gv : null;
                if (hasGroup && !SameValue(key, lastGroup))
                {
                    r = WriteSubtotalRow(ws, sheet, columns, lastGroup, groupRows, r);
                    groupRows.Clear();
                }
                lastGroup = key;
                hasGroup = true;
                groupRows.Add(row);
            }

            WriteDataRow(ws, sheet, columns, row, r, dataStart);
            r++;
        }

        if (groupEnabled && hasGroup && groupRows.Count > 0)
            r = WriteSubtotalRow(ws, sheet, columns, lastGroup, groupRows, r);

        var dataEnd = Math.Max(r - 1, dataStart);

        // 分组小计时，数据区包含小计行，Excel 自动筛选会把小计隐藏掉，这里关闭筛选
        if (groupEnabled) sheet.AutoFilter = false;

        // ---- 相同值纵向合并（如学校、供应商列；插入小计行时行号不再连续，跳过） ----
        if (rows.Count > 1 && !groupEnabled)
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var meta = sheet.Columns.FirstOrDefault(x =>
                    string.Equals(x.Field, columns[c], StringComparison.OrdinalIgnoreCase));
                if (meta is not { MergeSame: true }) continue;

                var start = dataStart;
                for (var row = dataStart + 1; row <= dataEnd + 1; row++)
                {
                    var same = row <= dataEnd &&
                               SameValue(rows[row - dataStart - 1], rows[row - dataStart], columns[c]);
                    if (same) continue;

                    if (row - 1 > start)
                    {
                        var range = ws.Cells[start, c + 1, row - 1, c + 1];
                        range.Merge = true;
                        range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                        range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                        range.Style.Border.BorderAround(ExcelBorderStyle.Hair, System.Drawing.Color.FromArgb(225, 225, 225));
                    }
                    start = row;
                }
            }
        }

        // ---- 列宽 ----
        for (var c = 0; c < columns.Count; c++)
        {
            var field = columns[c];
            var meta = sheet.Columns.FirstOrDefault(x =>
                string.Equals(x.Field, field, StringComparison.OrdinalIgnoreCase));

            if (meta?.Width is > 0)
            {
                ws.Column(c + 1).Width = meta.Width.Value;
            }
            else if (sheet.AutoWidth)
            {
                ws.Column(c + 1).AutoFit(10, 60);
                // 中文字符 AutoFit 偏窄，补足
                var maxLen = rows.Take(200)
                    .Select(x => DisplayLength(x.TryGetValue(field, out var vv) ? vv : null))
                    .DefaultIfEmpty(8).Max();
                ws.Column(c + 1).Width = Math.Clamp(maxLen + 4, 10, 60);
            }
        }

        // ---- 冻结 ----
        if (sheet.FreezeHeader && rows.Count > 0)
            ws.View.FreezePanes(dataStart, 1);

        // ---- 自动筛选 ----
        if (sheet.AutoFilter && rows.Count > 0)
            ws.Cells[headerRow, 1, dataEnd, colCount].AutoFilter = true;

        // ---- 合计行（可选） ----
        if (sheet.ShowSummary && rows.Count > 0)
        {
            var sumRow = dataEnd + 1;
            var summaryMap = sheet.Columns
                .Where(x => !string.IsNullOrWhiteSpace(x.Field))
                .GroupBy(x => x.Field, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            // 没有配置任何列的合计方式时，默认对“第一列以外的数值列”求和，
            // 这样用户只勾选“合计行”也能看到数字，而不是只有“合计”两个字
            var autoMode = !sheet.Columns.Any(c => !string.IsNullOrWhiteSpace(c.Summary));
            var autoSum = new bool[columns.Count];
            if (autoMode)
            {
                for (var c = 1; c < columns.Count; c++)
                    autoSum[c] = IsNumericColumn(rows, columns[c]);
            }

            string? SummaryOf(string field, int index)
            {
                if (summaryMap.TryGetValue(field, out var spec) && NormalizeSummary(spec.Summary) is { } s)
                    return s;
                return autoSum[index] ? "sum" : null;
            }

            // “合计”文字优先放在第一个不参与合计的列；所有列都参与合计时占用第一列
            var labelCol = -1;
            for (var c = 0; c < columns.Count; c++)
            {
                if (SummaryOf(columns[c], c) == null) { labelCol = c; break; }
            }
            if (labelCol < 0) labelCol = 0;

            var rowRange = ws.Cells[sumRow, 1, sumRow, colCount];
            rowRange.Style.Font.Bold = sheet.SummaryBold;
            rowRange.Style.Fill.PatternType = ExcelFillStyle.Solid;
            rowRange.Style.Fill.BackgroundColor.SetColor(sheet.SummaryBackColor);
            rowRange.Style.Border.Top.Style = ExcelBorderStyle.Thin;
            rowRange.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;

            for (var c = 0; c < columns.Count; c++)
            {
                var field = columns[c];
                var cell = ws.Cells[sumRow, c + 1];

                if (c == labelCol)
                {
                    cell.Value = string.IsNullOrWhiteSpace(sheet.SummaryLabel) ? "合计" : sheet.SummaryLabel;
                    continue;
                }

                var summary = SummaryOf(field, c);
                if (summary == null) continue;

                summaryMap.TryGetValue(field, out var meta);

                if (groupEnabled)
                {
                    // 数据区含小计行，用公式会把小计算两遍，改为按明细数据直接计算
                    var aggregated = Aggregate(rows, field, summary);
                    if (aggregated == null) continue;
                    cell.Value = aggregated.Value;
                }
                else
                {
                    var colLetter = OfficeOpenXml.ExcelCellAddress.GetColumnLetter(c + 1);
                    var range = $"{colLetter}{dataStart}:{colLetter}{dataEnd}";
                    cell.Formula = summary switch
                    {
                        "avg" => $"AVERAGE({range})",
                        // 计数按非空单元格统计（与分组小计的 Aggregate 口径一致，文本列也能正确计数）
                        "count" => $"COUNTA({range})",
                        _ => $"SUM({range})"
                    };
                }

                if (!string.IsNullOrWhiteSpace(meta?.Format))
                    cell.Style.Numberformat.Format = meta!.Format;
                cell.Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            }
        }

        // ---- 表尾备注（可多行，支持 {param.x} / {meta.x} / 首行字段 / {user} / {date}）----
        if (sheet.Footers is { Count: > 0 })
        {
            var footRow = dataEnd + 2;
            foreach (var line in sheet.Footers.Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                ws.Cells[footRow, 1, footRow, colCount].Merge = true;
                ws.Cells[footRow, 1].Value = Resolve(line, data, ctx);
                ws.Cells[footRow, 1, footRow, colCount].Style.Font.Size = 10;
                ws.Cells[footRow, 1, footRow, colCount].Style.HorizontalAlignment =
                    sheet.FooterAlign?.ToLowerInvariant() switch
                    {
                        "center" => ExcelHorizontalAlignment.Center,
                        "right" => ExcelHorizontalAlignment.Right,
                        _ => ExcelHorizontalAlignment.Left
                    };
                footRow++;
            }
        }

        // ---- 图表（按字段拆分时画在当前 Sheet 内，引用本 Sheet 的数据）----
        if (chartCfg is not null)
            AddChart(ws, sheet, data, columns, chartCfg, headerRow, colCount + 3, colCount);

        // ---- 页面设置 ----
        var ps = ws.PrinterSettings;
        ps.PaperSize = sheet.PaperSize?.ToUpperInvariant() switch
        {
            "A3" => ePaperSize.A3,
            "A5" => ePaperSize.A5,
            "LETTER" => ePaperSize.Letter,
            _ => ePaperSize.A4
        };
        ps.Orientation = sheet.Orientation?.ToUpperInvariant() == "PORTRAIT"
            ? eOrientation.Portrait
            : eOrientation.Landscape;
        ps.FitToWidth = 1;
        ps.FitToHeight = 0;
        ps.HorizontalCentered = true;
        ws.PrinterSettings.ShowGridLines = false;

        // ---- 页脚页码 ----
        if (sheet.ShowPageNumber)
        {
            ws.HeaderFooter.OddFooter.CenteredText = "第 &P 页 / 共 &N 页";
            ws.HeaderFooter.OddFooter.RightAlignedText = "&Z&F";
        }
    }

    // ================= 数据行 / 分组小计 =================

    private static void WriteDataRow(
        ExcelWorksheet ws, SheetSpec sheet, List<string> columns,
        Dictionary<string, object?> row, int r, int dataStart)
    {
        for (var c = 0; c < columns.Count; c++)
        {
            var field = columns[c];
            var meta = sheet.Columns.FirstOrDefault(x =>
                string.Equals(x.Field, field, StringComparison.OrdinalIgnoreCase));

            var cell = ws.Cells[r, c + 1];
            var value = row.TryGetValue(field, out var v) ? v : null;

            WriteCell(cell, value);

            if (meta != null)
            {
                if (!string.IsNullOrWhiteSpace(meta.Format))
                    cell.Style.Numberformat.Format = meta.Format;
                cell.Style.HorizontalAlignment = meta.Align?.ToLowerInvariant() switch
                {
                    "left" => ExcelHorizontalAlignment.Left,
                    "center" => ExcelHorizontalAlignment.Center,
                    "right" => ExcelHorizontalAlignment.Right,
                    // 未指定对齐时按数据类型走常规习惯：数字右对齐、文本左对齐，
                    // 否则数字被强制左对齐、小计/合计却右对齐，整张表看起来参差不齐
                    _ => IsNumericValue(value) ? ExcelHorizontalAlignment.Right : ExcelHorizontalAlignment.Left
                };

                if (meta.Bold) cell.Style.Font.Bold = true;
                if (meta.FontSize is > 0) cell.Style.Font.Size = (float)meta.FontSize.Value;
                if (TryParseColor(meta.FontColor, out var fontColor))
                    cell.Style.Font.Color.SetColor(fontColor);
                if (TryParseColor(meta.BackColor, out var backColor))
                {
                    cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    cell.Style.Fill.BackgroundColor.SetColor(backColor);
                }
            }

            // 斑马纹（列上自定义了背景色时不再覆盖）
            if (sheet.AlternatingRows && (r - dataStart) % 2 == 1 && meta?.BackColor is null)
            {
                cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(sheet.AlternatingBackColor);
            }

            // 条件格式（最后应用，优先级最高）
            if (meta?.Conditions is { Count: > 0 })
                ApplyConditions(cell, value, meta.Conditions);

            cell.Style.Border.BorderAround(ExcelBorderStyle.Hair, System.Drawing.Color.FromArgb(225, 225, 225));
        }
    }

    /// <summary>在分组数据后写一行小计，返回下一行号</summary>
    private static int WriteSubtotalRow(
        ExcelWorksheet ws, SheetSpec sheet, List<string> columns,
        object? groupKey, List<Dictionary<string, object?>> groupRows, int r)
    {
        var colCount = Math.Max(columns.Count, 1);
        var range = ws.Cells[r, 1, r, colCount];
        range.Style.Font.Bold = true;
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(sheet.SummaryBackColor);
        range.Style.Border.Top.Style = ExcelBorderStyle.Thin;
        range.Style.Border.Bottom.Style = ExcelBorderStyle.Hair;

        var groupIndex = columns.FindIndex(c =>
            string.Equals(c, sheet.GroupBy, StringComparison.OrdinalIgnoreCase));

        for (var c = 0; c < columns.Count; c++)
        {
            var field = columns[c];
            var meta = sheet.Columns.FirstOrDefault(x =>
                string.Equals(x.Field, field, StringComparison.OrdinalIgnoreCase));
            var cell = ws.Cells[r, c + 1];

            if (c == groupIndex)
            {
                var key = groupKey == null ? "" : TextOf(groupKey);
                var label = string.IsNullOrWhiteSpace(sheet.GroupSubtotalLabel) ? "小计" : sheet.GroupSubtotalLabel;
                cell.Value = (key.Length > 0 ? key + " " : "") + label;
                continue;
            }

            var mode = NormalizeSummary(meta?.Summary);
            if (mode == null && IsNumericColumn(groupRows, field)) mode = "sum";
            if (mode == null) continue;

            var aggregated = Aggregate(groupRows, field, mode);
            if (aggregated == null) continue;

            cell.Value = aggregated.Value;
            cell.Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            if (!string.IsNullOrWhiteSpace(meta?.Format))
                cell.Style.Numberformat.Format = meta!.Format;
        }

        return r + 1;
    }

    private static double? Aggregate(
        List<Dictionary<string, object?>> rows, string field, string mode)
    {
        var values = new List<double>();
        var nonNull = 0;
        foreach (var row in rows)
        {
            if (!row.TryGetValue(field, out var v) || v is null or DBNull) continue;
            nonNull++;
            if (v is byte or sbyte or short or ushort or int or uint or long or ulong
                or float or double or decimal)
                values.Add(Convert.ToDouble(v));
        }

        return mode switch
        {
            "count" => nonNull,
            "avg" => values.Count == 0 ? null : Math.Round(values.Average(), 4),
            _ => values.Count == 0 ? null : values.Sum()
        };
    }

    /// <summary>条件格式：数值比较优先，无法转数值时按字符串比较</summary>
    private static void ApplyConditions(ExcelRange cell, object? value, IEnumerable<ConditionRule> rules)
    {
        foreach (var rule in rules)
        {
            if (!MatchCondition(value, rule)) continue;
            if (rule.Bold) cell.Style.Font.Bold = true;
            if (TryParseColor(rule.FontColor, out var fc)) cell.Style.Font.Color.SetColor(fc);
            if (TryParseColor(rule.BackColor, out var bc))
            {
                cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(bc);
            }
        }
    }

    private static bool MatchCondition(object? value, ConditionRule rule)
    {
        if (value is null or DBNull) return false;
        var op = (rule.Op ?? "gt").Trim().ToLowerInvariant();
        var text = TextOf(value);

        if (op == "contains")
            return !string.IsNullOrEmpty(rule.Value) &&
                   text.Contains(rule.Value, StringComparison.OrdinalIgnoreCase);

        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        if (double.TryParse(text, System.Globalization.NumberStyles.Any, invariant, out var num) &&
            double.TryParse(rule.Value, System.Globalization.NumberStyles.Any, invariant, out var v1))
        {
            double.TryParse(rule.Value2, System.Globalization.NumberStyles.Any, invariant, out var v2);
            return op switch
            {
                "gt" => num > v1,
                "gte" => num >= v1,
                "lt" => num < v1,
                "lte" => num <= v1,
                "eq" => Math.Abs(num - v1) < 1e-9,
                "ne" => Math.Abs(num - v1) >= 1e-9,
                "between" => num >= v1 && num <= v2,
                _ => false
            };
        }

        var cmp = string.Compare(text, rule.Value ?? "", StringComparison.OrdinalIgnoreCase);
        return op switch
        {
            "gt" => cmp > 0,
            "gte" => cmp >= 0,
            "lt" => cmp < 0,
            "lte" => cmp <= 0,
            "eq" => cmp == 0,
            "ne" => cmp != 0,
            _ => false
        };
    }

    private static string TextOf(object? value) => value switch
    {
        null or DBNull => "",
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss"),
        DateOnly d => d.ToString("yyyy-MM-dd"),
        _ => value.ToString() ?? ""
    };

    /// <summary>标量值是否相同（分组边界判断，空值不合并）</summary>
    private static bool SameValue(object? a, object? b)
    {
        if (a is null or DBNull || b is null or DBNull) return false;
        return string.Equals(a.ToString(), b.ToString(), StringComparison.Ordinal);
    }

    /// <summary>两行的同名列值是否相同（空值不参与合并）</summary>
    private static bool SameValue(Dictionary<string, object?> a, Dictionary<string, object?> b, string field)
    {
        a.TryGetValue(field, out var va);
        b.TryGetValue(field, out var vb);
        if (va is null or DBNull || vb is null or DBNull) return false;
        return string.Equals(Convert.ToString(va), Convert.ToString(vb), StringComparison.Ordinal);
    }

    /// <summary>归一化合计方式：sum / avg / count</summary>
    private static string? NormalizeSummary(string? summary)
    {
        return summary?.Trim().ToLowerInvariant() switch
        {
            "sum" => "sum",
            "avg" or "average" => "avg",
            "count" => "count",
            _ => null
        };
    }

    /// <summary>判断某列能否自动求和（只认真正的数值类型，编号类字符串不参与）</summary>
    private static bool IsNumericValue(object? v) =>
        v is byte or sbyte or short or ushort or int or uint or long or ulong
            or float or double or decimal;

    private static bool IsNumericColumn(List<Dictionary<string, object?>> rows, string field)
    {
        var seen = 0;
        foreach (var row in rows.Take(200))
        {
            if (!row.TryGetValue(field, out var v) || v is null or DBNull) continue;
            if (v is not (byte or sbyte or short or ushort or int or uint or long or ulong
                or float or double or decimal))
                return false;
            seen++;
        }
        return seen > 0;
    }

    /// <summary>#RRGGBB / #AARRGGBB → Color</summary>
    private static bool TryParseColor(string? hex, out System.Drawing.Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var h = hex.Trim().TrimStart('#');
        if (h.Length == 8) h = h[..6];
        if (h.Length != 6) return false;
        try
        {
            color = System.Drawing.Color.FromArgb(
                Convert.ToInt32(h[..2], 16),
                Convert.ToInt32(h.Substring(2, 2), 16),
                Convert.ToInt32(h.Substring(4, 2), 16));
            return true;
        }
        catch { return false; }
    }

    /// <summary>解析标题/副标题/表尾里的占位符</summary>
    private static string Resolve(string? text, SheetData data, Dictionary<string, object?> ctx)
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

        var firstRow = data.Rows.FirstOrDefault();
        var s = text;

        s = System.Text.RegularExpressions.Regex.Replace(s,
            @"\{param[:.]([A-Za-z0-9_]+)\}", m => FromCtx(m.Groups[1].Value));
        s = System.Text.RegularExpressions.Regex.Replace(s,
            @"\{meta\.([A-Za-z0-9_]+)\}", m => FromRow(m.Groups[1].Value, data.Meta));
        s = System.Text.RegularExpressions.Regex.Replace(s,
            @"\{row\.([A-Za-z0-9_]+)\}", m => FromRow(m.Groups[1].Value, firstRow));
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\{([A-Za-z0-9_]+)\}", m =>
        {
            var key = m.Groups[1].Value;
            var meta = FromRow(key, data.Meta);
            if (meta.Length > 0) return meta;
            var row = FromRow(key, firstRow);
            if (row.Length > 0) return row;
            var c = FromCtx(key);
            return c.Length > 0 ? c : m.Value;
        });

        return s;
    }

    private static void WriteCell(ExcelRange cell, object? value)
    {
        switch (value)
        {
            case null or DBNull:
                cell.Value = null;
                break;
            case DateTime dt:
                cell.Value = dt;
                cell.Style.Numberformat.Format = "yyyy-mm-dd hh:mm:ss";
                break;
            case DateOnly d:
                cell.Value = d.ToDateTime(TimeOnly.MinValue);
                cell.Style.Numberformat.Format = "yyyy-mm-dd";
                break;
            case bool b:
                cell.Value = b;
                break;
            case decimal or double or float or int or long or short or byte:
                cell.Value = Convert.ToDouble(value);
                break;
            case Guid g:
                cell.Value = g.ToString();
                break;
            default:
                cell.Value = value.ToString();
                break;
        }
    }

    private static int DisplayLength(object? value)
    {
        var s = value switch
        {
            null or DBNull => "",
            DateTime dt => "yyyy-mm-dd hh:mm:ss",
            _ => value.ToString() ?? ""
        };
        var len = 0;
        foreach (var ch in s) len += ch > 127 ? 2 : 1;
        return len;
    }

    // ================= 图表（写入 Excel 原生图表，与页面 ECharts 一致）=================

    /// <summary>模板 chartConfig 的简化模型，字段与前端 ReportChart.vue 的 ChartConfig 对齐</summary>
    private sealed class ExcelChartConfig
    {
        public string? Type { get; set; }
        public string? Title { get; set; }
        public string Dimension { get; set; } = "";
        public List<string> Measures { get; set; } = new();
        public bool Horizontal { get; set; }
        public bool Stack { get; set; }
        public bool Smooth { get; set; }
        public bool ShowLegend { get; set; } = true;
    }

    private static ExcelChartConfig? ParseChartConfig(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var cfg = JsonSerializer.Deserialize<ExcelChartConfig>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (cfg is null || string.IsNullOrWhiteSpace(cfg.Dimension) || cfg.Measures.Count == 0) return null;
            return cfg;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>图表单独成页：数据写在右侧隐藏列，图表浮在该页左上角</summary>
    // ================= 动态多 Sheet（按字段值拆分） =================

    /// <summary>按指定字段的不同值把一张表拆成多个 Sheet，名称即字段值</summary>
    private static void BuildSplitSheets(
        ExcelPackage package,
        SheetSpec sheet,
        ReportTemplate template,
        SheetData data,
        Dictionary<string, string> labels,
        Dictionary<string, object?> ctx,
        ExcelChartConfig? chartCfg)
    {
        var field = sheet.SplitByField!.Trim().TrimStart('@');
        var rows = data.Rows;
        var keyCol = data.Columns.FirstOrDefault(c => string.Equals(c, field, StringComparison.OrdinalIgnoreCase))
                     ?? rows.FirstOrDefault()?.Keys.FirstOrDefault(k => string.Equals(k, field, StringComparison.OrdinalIgnoreCase))
                     ?? field;

        // 按首次出现顺序分组，保证导出顺序与查询结果一致
        var order = new List<string>();
        var groups = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var raw = row.TryGetValue(keyCol, out var v) && v is not null and not DBNull
                ? Convert.ToString(v) ?? ""
                : "";
            var key = string.IsNullOrWhiteSpace(raw) ? "(空白)" : raw.Trim();
            if (!groups.TryGetValue(key, out var list))
            {
                groups[key] = list = new List<Dictionary<string, object?>>();
                order.Add(key);
            }
            list.Add(row);
        }

        // 无数据时退回单 Sheet，避免导出空文件
        if (order.Count == 0)
        {
            BuildSheet(package, sheet, template, data, labels, ctx, chartCfg);
            return;
        }

        // 数量上限可配：超出部分合并到「其他」，避免一个查询生成上百个 Sheet
        var max = sheet.SplitMax > 0 ? Math.Clamp(sheet.SplitMax, 1, 200) : 50;
        var picked = order;
        var overflowRows = new List<Dictionary<string, object?>>();
        if (order.Count > max)
        {
            var keep = Math.Max(1, max - 1);
            picked = order.Take(keep).ToList();
            foreach (var k in order.Skip(keep))
                overflowRows.AddRange(groups[k]);
        }

        foreach (var k in picked)
        {
            var spec = sheet.CloneWith(BuildSplitName(sheet, k), BuildSplitTitle(sheet, k));
            BuildSheet(package, spec, template, new SheetData(k, data.Columns, groups[k], data.Meta),
                labels, ctx, chartCfg);
        }

        if (overflowRows.Count > 0)
        {
            const string other = "其他";
            var spec = sheet.CloneWith(BuildSplitName(sheet, other), BuildSplitTitle(sheet, other));
            BuildSheet(package, spec, template, new SheetData(other, data.Columns, overflowRows, data.Meta),
                labels, ctx, chartCfg);
        }
    }

    /// <summary>动态拆分的页签名：名称模板含占位符时按模板走，否则直接用分组值</summary>
    private static string BuildSplitName(SheetSpec sheet, string value)
    {
        var tpl = sheet.SplitNameTemplate;
        // 没有占位符时用分组值，避免每页同名只能靠 _2 _3 区分
        if (string.IsNullOrWhiteSpace(tpl) || !tpl.Contains('{')) return value;
        return tpl.Replace("{value}", value, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>动态拆分的每个 Sheet 标题：{value} 替换成分组值；未配置标题则不显示标题</summary>
    private static string BuildSplitTitle(SheetSpec sheet, string value)
    {
        if (!string.IsNullOrWhiteSpace(sheet.SplitTitleTemplate))
            return sheet.SplitTitleTemplate.Replace("{value}", value, StringComparison.OrdinalIgnoreCase);
        // 没有标题模板就沿用原标题（为空则不显示，不再自动用分组值当标题）
        return sheet.Title ?? "";
    }

    private static void BuildChartSheet(
        ExcelPackage package, SheetSpec sheet, SheetData data,
        List<string> fallbackColumns, ExcelChartConfig cfg)
    {
        if (data.Rows.Count == 0) return;

        var columns = data.Columns.Count > 0 ? data.Columns : fallbackColumns;
        var baseName = "图表";
        var sheetName = baseName;
        var dup = 1;
        while (package.Workbook.Worksheets.Any(w => w.Name == sheetName))
            sheetName = $"{baseName}_{++dup}";

        var ws = package.Workbook.Worksheets.Add(sheetName);
        ws.View.ShowGridLines = false;
        AddChart(ws, sheet, data, columns, cfg, headerRow: 1, helperCol: 10, anchorCol: 0);

        // 图表页没有可见单元格时，Excel 打开会定位到 A1，正好显示图表
        ws.View.TopLeftCell = "A1";
    }

    private static void AddChart(
        ExcelWorksheet ws, SheetSpec sheet, SheetData data,
        List<string> columns, ExcelChartConfig cfg, int headerRow, int helperCol, int anchorCol)
    {
        var rows = data.Rows;
        if (rows.Count == 0) return;

        var dimField = columns.FirstOrDefault(c =>
            string.Equals(c, cfg.Dimension, StringComparison.OrdinalIgnoreCase));
        if (dimField == null) return;

        var measureFields = cfg.Measures
            .Select(m => columns.FirstOrDefault(c => string.Equals(c, m, StringComparison.OrdinalIgnoreCase)))
            .Where(c => c != null)
            .Cast<string>()
            .ToList();
        if (measureFields.Count == 0) return;

        var isScatter = string.Equals(cfg.Type, "scatter", StringComparison.OrdinalIgnoreCase);
        var isPie = string.Equals(cfg.Type, "pie", StringComparison.OrdinalIgnoreCase);

        // 与前端 ReportChart.aggregate 一致：按维度分组求和（散点图不聚合，取原始点）
        var order = new List<string>();
        var buckets = new Dictionary<string, double[]>();
        for (var k = 0; k < rows.Count; k++)
        {
            var row = rows[k];
            var key = isScatter ? "p" + k : TextOf(row.TryGetValue(dimField, out var dv) ? dv : null);
            if (string.IsNullOrEmpty(key)) key = "(空)";

            if (!buckets.TryGetValue(key, out var bucket))
            {
                bucket = new double[measureFields.Count];
                buckets[key] = bucket;
                order.Add(key);
            }
            for (var i = 0; i < measureFields.Count; i++)
                bucket[i] += ToDouble(row.TryGetValue(measureFields[i], out var v) ? v : null);
        }

        if (order.Count == 0) return;

        // 写入本页右侧的隐藏数据区，图表引用该区域
        ws.Cells[headerRow, helperCol].Value = ColumnChartTitle(sheet, dimField);
        for (var i = 0; i < measureFields.Count; i++)
            ws.Cells[headerRow, helperCol + 1 + i].Value = ColumnChartTitle(sheet, measureFields[i]);

        var n = order.Count;
        for (var k = 0; k < n; k++)
        {
            // X 轴/扇区标签：散点用维度数值，其余用维度文本
            ws.Cells[headerRow + 1 + k, helperCol].Value = isScatter
                ? (object)ToDouble(rows[k].TryGetValue(dimField, out var dv) ? dv : null)
                : order[k];

            var vals = buckets[order[k]];
            for (var i = 0; i < measureFields.Count; i++)
                ws.Cells[headerRow + 1 + k, helperCol + 1 + i].Value = vals[i];
        }

        var chart = ws.Drawings.AddChart("drchart_" + Guid.NewGuid().ToString("N"), ResolveChartType(cfg));
        var title = string.IsNullOrWhiteSpace(cfg.Title) ? sheet.Title : cfg.Title;
        if (!string.IsNullOrWhiteSpace(title)) chart.Title.Text = title;

        // 辅助数据列是隐藏列，必须允许绘制隐藏行列数据，否则 Excel 打开后图表为空白
        chart.ShowHiddenData = true;

        var xRange = ws.Cells[headerRow + 1, helperCol, headerRow + n, helperCol];
        var seriesCount = isPie ? 1 : measureFields.Count;
        for (var i = 0; i < seriesCount; i++)
        {
            var yRange = ws.Cells[headerRow + 1, helperCol + 1 + i, headerRow + n, helperCol + 1 + i];
            chart.Series.Add(yRange, xRange).Header = ColumnChartTitle(sheet, measureFields[i]);
        }

        if (cfg.ShowLegend)
            chart.Legend.Position = eLegendPosition.Bottom;
        else
            chart.Legend.Remove();

        // 浮在图表面左上角（数据在右侧隐藏列，不影响显示）
        chart.From.Column = anchorCol;
        chart.From.Row = 0;
        chart.SetSize(640, 360);

        for (var c = helperCol; c <= helperCol + measureFields.Count; c++)
            ws.Column(c).Hidden = true;
    }

    private static string ColumnChartTitle(SheetSpec sheet, string field)
    {
        var meta = sheet.Columns.FirstOrDefault(x =>
            string.Equals(x.Field, field, StringComparison.OrdinalIgnoreCase));
        return meta?.Title is { Length: > 0 } t ? t : field;
    }

    private static eChartType ResolveChartType(ExcelChartConfig cfg)
    {
        var t = (cfg.Type ?? "").Trim().ToLowerInvariant();
        return t switch
        {
            "pie" => eChartType.Pie,
            "scatter" => eChartType.XYScatter,
            "line" => cfg.Stack ? eChartType.LineStacked : eChartType.Line,
            "area" => cfg.Stack ? eChartType.AreaStacked : eChartType.Area,
            "bar" => cfg.Horizontal
                ? (cfg.Stack ? eChartType.BarStacked : eChartType.BarClustered)
                : (cfg.Stack ? eChartType.ColumnStacked : eChartType.ColumnClustered),
            _ => eChartType.ColumnClustered
        };
    }

    private static double ToDouble(object? v)
    {
        return v switch
        {
            null or DBNull => 0,
            string s => double.TryParse(s,
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0,
            byte or sbyte or short or ushort or int or uint or long or ulong
                or float or double or decimal => Convert.ToDouble(v),
            _ => double.TryParse(Convert.ToString(v),
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0
        };
    }

    private static string BuildCsv(List<Dictionary<string, object?>> rows, List<string> columns)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join(",", columns.Select(Escape)));
        foreach (var row in rows)
            sb.AppendLine(string.Join(",", columns.Select(c => Escape(row.TryGetValue(c, out var v) ? v?.ToString() : ""))));
        return sb.ToString();

        static string Escape(string? v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            if (v.Contains(',') || v.Contains('"') || v.Contains('\n') || v.Contains('\r'))
                return "\"" + v.Replace("\"", "\"\"") + "\"";
            return v;
        }
    }

    private static string SafeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        // 这几个字符在 Windows 文件名里合法，但会破坏下载 URL，统一替换
        name = name.Replace('#', '_').Replace('%', '_');
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name)) return "report";
        return name.Length > 80 ? name[..80] : name;
    }

    // ================= SheetConfigs 解析 =================

    private static SheetSpecRoot ParseSheetConfig(ReportTemplate template, List<string> columns)
    {
        if (!string.IsNullOrWhiteSpace(template.SheetConfigs))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<SheetSpecRoot>(
                    template.SheetConfigs,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                if (parsed?.Sheets is { Count: > 0 })
                {
                    foreach (var s in parsed.Sheets)
                    {
                        if (string.IsNullOrWhiteSpace(s.Name)) s.Name = template.Code;
                        if (string.IsNullOrWhiteSpace(s.Title)) s.Title = template.Name;
                    }
                    return parsed;
                }
            }
            catch { /* 配置不合法时回落到默认 */ }
        }

        return new SheetSpecRoot
        {
            Sheets =
            [
                new SheetSpec
                {
                    Name = SafeSheetName(template.Code),
                    Title = template.Name,
                    ShowTitle = true,
                    ShowSubTitle = true,
                    AutoWidth = true,
                    FreezeHeader = true,
                    AlternatingRows = true,
                    AutoFilter = true,
                    ShowPageNumber = true,
                    Columns = columns.Select(c => new ColumnSpec { Field = c }).ToList()
                }
            ]
        };
    }

    private static string SafeSheetName(string name)
    {
        foreach (var c in new[] { ':', '\\', '/', '?', '*', '[', ']' })
            name = name.Replace(c, '_');
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name)) return "Sheet1";
        return name.Length > 31 ? name[..31] : name;
    }
}

// ================= 配置模型 =================

public sealed class SheetSpecRoot
{
    public List<SheetSpec> Sheets { get; set; } = new();
}

public sealed class SheetSpec
{
    public string Name { get; set; } = "Sheet1";
    public string? Title { get; set; }
    public bool ShowTitle { get; set; } = true;
    public int TitleFontSize { get; set; } = 16;
    public bool ShowSubTitle { get; set; } = true;
    public string SubTitleTemplate { get; set; } = "导出时间：{date}　模板：{template}";
    /// <summary>该 Sheet 的独立数据 SQL（为空则复用主 SQL）</summary>
    public string? Sql { get; set; }
    /// <summary>取标题/备注用的元信息 SQL（返回单行，占位符用 {meta.字段}）</summary>
    public string? MetaSql { get; set; }
    /// <summary>表尾备注行，支持 {param.x} / {meta.x} / 首行字段 / {user}</summary>
    public List<string> Footers { get; set; } = new();
    /// <summary>表尾备注对齐：left / center / right（默认左对齐）</summary>
    public string? FooterAlign { get; set; } = "left";
    public bool AutoWidth { get; set; } = true;
    public bool FreezeHeader { get; set; } = true;
    public bool AlternatingRows { get; set; } = true;
    public bool AutoFilter { get; set; } = true;
    public bool ShowSummary { get; set; } = false;
    /// <summary>分组字段：按该列相同的相邻行分组（数据需先按该列排序）</summary>
    public string? GroupBy { get; set; }
    /// <summary>是否每组后插入小计行</summary>
    public bool GroupSubtotal { get; set; } = false;
    /// <summary>小计行前缀文字，如「小计」</summary>
    public string GroupSubtotalLabel { get; set; } = "小计";
    /// <summary>按该字段的不同值拆分为多个 Sheet（动态多 Sheet），如 region</summary>
    public string? SplitByField { get; set; }
    /// <summary>动态拆分生成的最大 Sheet 数（超出合并到「其他」），默认 50</summary>
    public int SplitMax { get; set; } = 50;
    /// <summary>拆分后每个 Sheet 的标题模板，{value} 会替换成分组字段的值</summary>
    public string? SplitTitleTemplate { get; set; }
    /// <summary>拆分后每个 Sheet 的页签名模板，{value} 会替换成分组字段的值（默认 {value}）</summary>
    public string? SplitNameTemplate { get; set; }

    /// <summary>复制一份配置并替换 Sheet 名/标题（用于动态拆分）</summary>
    public SheetSpec CloneWith(string name, string? title)
    {
        var c = (SheetSpec)MemberwiseClone();
        c.Name = name;
        c.Title = title;
        return c;
    }
    /// <summary>合计行左侧文字</summary>
    public string SummaryLabel { get; set; } = "合计";
    public bool SummaryBold { get; set; } = true;
    public string? SummaryBackColorHex { get; set; } = "#F0F3F8";
    public bool ShowPageNumber { get; set; } = true;
    public string? PaperSize { get; set; } = "A4";
    public string? Orientation { get; set; } = "Landscape";
    public string HeaderColorHex { get; set; } = "#2F5CFF";
    public List<ColumnSpec> Columns { get; set; } = new();

    // ---- 仅运行时使用（不参与 JSON 序列化） ----
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Drawing.Color HeaderBackColor => ParseColor(HeaderColorHex, System.Drawing.Color.FromArgb(47, 92, 255));

    [System.Text.Json.Serialization.JsonIgnore]
    public System.Drawing.Color HeaderFontColor => System.Drawing.Color.White;

    [System.Text.Json.Serialization.JsonIgnore]
    public System.Drawing.Color AlternatingBackColor => System.Drawing.Color.FromArgb(247, 249, 252);

    [System.Text.Json.Serialization.JsonIgnore]
    public System.Drawing.Color SummaryBackColor =>
        ParseColor(SummaryBackColorHex, System.Drawing.Color.FromArgb(240, 243, 248));

    private static System.Drawing.Color ParseColor(string? hex, System.Drawing.Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try
        {
            var h = hex.TrimStart('#');
            if (h.Length != 6) return fallback;
            return System.Drawing.Color.FromArgb(
                Convert.ToInt32(h[..2], 16),
                Convert.ToInt32(h.Substring(2, 2), 16),
                Convert.ToInt32(h.Substring(4, 2), 16));
        }
        catch { return fallback; }
    }
}

public sealed class ColumnSpec
{
    public string Field { get; set; } = "";
    public string? Title { get; set; }
    public double? Width { get; set; }
    public string? Align { get; set; }        // left / center / right
    public string? Format { get; set; }        // 0.00 / yyyy-mm-dd / #,##0
    public string? Summary { get; set; }       // sum / avg / count
    /// <summary>整列加粗</summary>
    public bool Bold { get; set; }
    /// <summary>整列字体颜色，如 #C0392B</summary>
    public string? FontColor { get; set; }
    /// <summary>整列背景色，如 #FFF7E6</summary>
    public string? BackColor { get; set; }
    /// <summary>整列字号</summary>
    public double? FontSize { get; set; }
    /// <summary>相同值的相邻单元格纵向合并（适合学校、供应商这类分组列）</summary>
    public bool MergeSame { get; set; }
    /// <summary>条件格式：满足条件时高亮单元格（如低于目标值标红）</summary>
    public List<ConditionRule>? Conditions { get; set; }
}

/// <summary>单元格条件格式规则</summary>
public sealed class ConditionRule
{
    /// <summary>gt / gte / lt / lte / eq / ne / contains / between</summary>
    public string Op { get; set; } = "gt";
    public string? Value { get; set; }
    public string? Value2 { get; set; }
    public string? FontColor { get; set; }
    public string? BackColor { get; set; }
    public bool Bold { get; set; }
}
