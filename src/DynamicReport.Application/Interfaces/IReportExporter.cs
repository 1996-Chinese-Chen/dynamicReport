using DynamicReport.Domain.Entities;

namespace DynamicReport.Application.Interfaces;

/// <summary>导出用的单个 Sheet 数据（每个 Sheet 可来自不同 SQL）</summary>
public record SheetData(
    string Name,
    List<string> Columns,
    List<Dictionary<string, object?>> Rows,
    Dictionary<string, object?>? Meta = null);

/// <summary>
/// 报表导出接口（Application 层定义，Infrastructure 实现）
/// </summary>
public interface IReportExporter
{
    Task<string> ExportAsync(
        ReportTemplate template,
        List<SheetData> sheets,
        Dictionary<string, string> columnLabels,
        Dictionary<string, object?> context,
        string format);
}
