using System.Text.Json;
using System.Text.Json.Serialization;

namespace DynamicReport.Sdk;

public sealed record OpenTemplate(
    int Id,
    string Code,
    string Name,
    string? Category,
    string? Description,
    string OutputType,
    List<OpenParameter> Parameters);

public sealed record OpenParameter(
    string Name,
    string Type,
    bool Required,
    string? DefaultValue,
    string? Description);

public sealed record ReportData(
    string TemplateCode,
    string TemplateName,
    int ExecutionTimeMs,
    List<string> Columns,
    List<Dictionary<string, JsonElement>> Rows,
    int TotalCount,
    bool Paginated = false,
    int? PageCount = null,
    string? DownloadUrl = null);

public sealed record SignedFile(string FileName, string Url, DateTimeOffset ExpiresAt);

internal sealed record ApiResponse<T>(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("data")] T? Data,
    [property: JsonPropertyName("message")] string? Message,
    [property: JsonPropertyName("errorCode")] string? ErrorCode);

public sealed class DynamicReportException(string message, string? errorCode = null, int? statusCode = null)
    : Exception(message)
{
    public string? ErrorCode { get; } = errorCode;
    public int? StatusCode { get; } = statusCode;
}
