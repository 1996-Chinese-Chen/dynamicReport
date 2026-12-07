using System.Text;
using System.Text.Json;

namespace DynamicReport.Sdk;

/// <summary>
/// 动态报表 SDK 客户端（密钥鉴权）。
/// 用法：
///   using var client = new DynamicReportClient("http://localhost:5000", "dr_xxx");
///   var templates = await client.GetTemplatesAsync();
///   var url = await client.RunToUrlAsync(15, new { startDate = "2026-01-01" });
/// </summary>
public sealed class DynamicReportClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public DynamicReportClient(string baseUrl, string apiKey, HttpClient? httpClient = null)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) throw new ArgumentException("baseUrl 不能为空", nameof(baseUrl));
        if (string.IsNullOrWhiteSpace(apiKey)) throw new ArgumentException("apiKey 不能为空", nameof(apiKey));

        _ownsHttp = httpClient is null;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Remove("X-Api-Key");
        _http.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
    }

    /// <summary>获取当前密钥可调用的模板及参数定义</summary>
    public Task<List<OpenTemplate>> GetTemplatesAsync(CancellationToken ct = default) =>
        SendAsync<List<OpenTemplate>>(HttpMethod.Get, "api/open/templates", null, ct);

    /// <summary>预览报表数据（默认最多 50 行）</summary>
    public Task<ReportData> PreviewAsync(
        int templateId, object? parameters = null, int maxRows = 50, CancellationToken ct = default) =>
        SendAsync<ReportData>(HttpMethod.Post, $"api/open/reports/{templateId}/preview",
            new { parameters, maxRows }, ct);

    /// <summary>生成报表并直接返回 JSON 数据</summary>
    public Task<ReportData> RunJsonAsync(
        int templateId, object? parameters = null, int pageSize = 0, int pageIndex = 1,
        CancellationToken ct = default) =>
        SendAsync<ReportData>(HttpMethod.Post, $"api/open/reports/{templateId}/run",
            new { parameters, format = "json", pageSize, pageIndex }, ct);

    /// <summary>生成 Excel/CSV 并返回短期有效的下载链接（预签名，无需再带密钥）</summary>
    public Task<SignedFile> RunToUrlAsync(
        int templateId, object? parameters = null, string format = "xlsx",
        CancellationToken ct = default) =>
        SendAsync<SignedFile>(HttpMethod.Post, $"api/open/reports/{templateId}/run",
            new { parameters, format, delivery = "url" }, ct);

    /// <summary>生成 Excel/CSV 并直接返回文件内容（不落 URL）</summary>
    public async Task<(byte[] Content, string FileName)> RunToFileAsync(
        int templateId, object? parameters = null, string format = "xlsx",
        CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/open/reports/{templateId}/run")
        {
            Content = JsonContent(new { parameters, format, delivery = "file" })
        };
        using var response = await _http.SendAsync(request, ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new DynamicReportException(
                ReadErrorMessage(bytes) ?? $"导出失败：HTTP {(int)response.StatusCode}",
                statusCode: (int)response.StatusCode);

        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                       ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                       ?? $"report.{format}";
        return (bytes, Uri.UnescapeDataString(fileName));
    }

    /// <summary>按签名 URL 下载文件内容</summary>
    public async Task<byte[]> DownloadAsync(string url, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            throw new DynamicReportException($"下载失败：HTTP {(int)response.StatusCode}",
                statusCode: (int)response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent(body);

        using var response = await _http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);

        ApiResponse<T>? wrapper = null;
        try { wrapper = JsonSerializer.Deserialize<ApiResponse<T>>(text, JsonOptions); } catch { /* 非 JSON 响应 */ }

        if (!response.IsSuccessStatusCode || wrapper is null || !wrapper.Success)
            throw new DynamicReportException(
                wrapper?.Message ?? $"请求失败：HTTP {(int)response.StatusCode}",
                wrapper?.ErrorCode, (int)response.StatusCode);

        return wrapper.Data!;
    }

    private static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");

    private static string? ReadErrorMessage(byte[] bytes)
    {
        try
        {
            var wrapper = JsonSerializer.Deserialize<ApiResponse<object>>(bytes, JsonOptions);
            return wrapper?.Message;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
