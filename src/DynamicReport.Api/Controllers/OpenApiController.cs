using DynamicReport.Application.Commands.Report;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

public record OpenTemplateItem(
    int Id, string Code, string Name, string? Category, string? Description,
    string OutputType, List<OpenParameterItem> Parameters);

public record OpenParameterItem(
    string Name, string Type, bool Required, string? DefaultValue, string? Description);

public record OpenPreviewRequest(Dictionary<string, object?>? Parameters, int MaxRows = 50);

public record OpenRunRequest(
    Dictionary<string, object?>? Parameters,
    string Format = "json",
    string Delivery = "file",
    int PageSize = 0,
    int PageIndex = 1);

public record OpenFileResult(string FileName, string Url, DateTimeOffset ExpiresAt);

/// <summary>
/// 第三方开放 API：使用租户生成的 API Key（X-Api-Key）调用，只允许访问被授权的模板。
/// 同时支持登录用户的 JWT 调用，便于管理端调试。
/// </summary>
[ApiController]
[Route("api/open")]
[Authorize]
public class OpenApiController(
    IReportDbContext db,
    ICurrentTenant tenant,
    ICurrentApiKey apiKey,
    IMediator mediator,
    IDownloadTokenService downloadTokens,
    IConfiguration configuration,
    IWebHostEnvironment env) : ControllerBase
{
    /// <summary>获取当前密钥可调用的报表模板及参数定义</summary>
    [HttpGet("templates")]
    public async Task<IActionResult> GetTemplates(CancellationToken ct)
    {
        var list = await db.Db.Queryable<ReportTemplate>()
            .Where(t => t.TenantId == tenant.TenantId && t.IsActive)
            .OrderBy(t => t.Name)
            .ToListAsync();

        if (apiKey.IsApiKey && apiKey.AllowedTemplateIds.Count > 0)
        {
            var allowed = apiKey.AllowedTemplateIds.ToHashSet();
            list = list.Where(t => allowed.Contains(t.Id)).ToList();
        }

        var ids = list.Select(t => t.Id).ToList();
        var parameters = ids.Count > 0
            ? await db.Db.Queryable<TemplateParameter>().Where(p => ids.Contains(p.TemplateId)).ToListAsync()
            : new List<TemplateParameter>();

        var items = list.Select(t => new OpenTemplateItem(
            t.Id, t.Code, t.Name, t.Category, t.Description, t.OutputType.ToString(),
            parameters.Where(p => p.TemplateId == t.Id)
                .OrderBy(p => p.SortOrder)
                .Select(p => new OpenParameterItem(
                    p.ParamName, p.ParamType.ToString(), p.IsRequired,
                    p.DefaultValue, p.Description))
                .ToList()))
            .ToList();

        return Ok(ApiResponse<List<OpenTemplateItem>>.Ok(items));
    }

    /// <summary>预览报表数据（最多 500 行）</summary>
    [HttpPost("reports/{templateId:int}/preview")]
    public async Task<IActionResult> Preview(int templateId, [FromBody] OpenPreviewRequest? request)
    {
        if (Denied(templateId) is { } denied) return denied;

        var maxRows = Math.Clamp(request?.MaxRows ?? 50, 1, 500);
        var result = await mediator.Send(new ExecuteReportCommand(
            null, templateId, request?.Parameters, maxRows, 1, "Json"));

        if (!result.Success)
            return StatusCode(result.ErrorCode == "API_KEY_SCOPE_DENIED" ? 403 : 400, result);

        return Ok(result);
    }

    /// <summary>
    /// 生成报表：
    /// format=json 返回数据；format=xlsx/csv + delivery=file 直接返回文件流；
    /// delivery=url 返回短期有效的签名下载链接。
    /// </summary>
    [HttpPost("reports/{templateId:int}/run")]
    public async Task<IActionResult> Run(int templateId, [FromBody] OpenRunRequest? request)
    {
        if (Denied(templateId) is { } denied) return denied;

        var format = (request?.Format ?? "json").Trim().ToLowerInvariant();
        var delivery = (request?.Delivery ?? "file").Trim().ToLowerInvariant();

        if (format == "json")
        {
            var jsonResult = await mediator.Send(new ExecuteReportCommand(
                null, templateId, request?.Parameters,
                request?.PageSize ?? 0, request?.PageIndex is > 0 ? request.PageIndex : 1, "Json"));

            return jsonResult.Success
                ? Ok(jsonResult)
                : StatusCode(jsonResult.ErrorCode == "API_KEY_SCOPE_DENIED" ? 403 : 400, jsonResult);
        }

        if (format is not ("xlsx" or "csv"))
            return BadRequest(ApiResponse.Fail("format 只支持 json / xlsx / csv", "VALIDATION_ERROR"));

        var exec = await mediator.Send(new ExecuteReportCommand(
            null, templateId, request?.Parameters,
            request?.PageSize ?? 0, request?.PageIndex is > 0 ? request.PageIndex : 1,
            format == "csv" ? "Csv" : "Excel"));

        if (!exec.Success)
            return StatusCode(exec.ErrorCode == "API_KEY_SCOPE_DENIED" ? 403 : 400, exec);

        var downloadUrl = exec.Data?.DownloadUrl;
        if (string.IsNullOrWhiteSpace(downloadUrl))
            return BadRequest(ApiResponse.Fail("报表生成失败：没有返回文件", "EXPORT_FAILED"));

        var fileName = Path.GetFileName(downloadUrl);
        var path = Path.Combine(ExportRoot(), "exports", fileName);
        if (!System.IO.File.Exists(path))
            return NotFound(ApiResponse.Fail("导出文件不存在", "FILE_NOT_FOUND"));

        if (delivery == "url")
        {
            var minutes = Math.Clamp(configuration.GetValue<int?>("ApiKey:DownloadUrlMinutes") ?? 30, 1, 1440);
            var expiresAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
            var token = downloadTokens.CreateToken(fileName, expiresAt);
            var url = $"{Request.Scheme}://{Request.Host}/api/open/download?token={Uri.EscapeDataString(token)}";
            return Ok(ApiResponse<OpenFileResult>.Ok(new OpenFileResult(fileName, url, expiresAt)));
        }

        var contentType = format == "csv"
            ? "text/csv"
            : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        return PhysicalFile(path, contentType, fileName);
    }

    /// <summary>通过签名链接下载导出文件（无需 API Key，链接短期有效）</summary>
    [HttpGet("download")]
    [AllowAnonymous]
    public IActionResult Download([FromQuery] string token)
    {
        if (!downloadTokens.TryValidate(token, out var fileName, out _))
            return StatusCode(401, ApiResponse.Fail("下载链接无效或已过期", "DOWNLOAD_TOKEN_INVALID"));

        // 只允许下载导出目录下的单个文件名，防止目录穿越
        var safeName = Path.GetFileName(fileName);
        if (!string.Equals(safeName, fileName, StringComparison.Ordinal) || safeName.Length == 0)
            return BadRequest(ApiResponse.Fail("非法的文件名", "VALIDATION_ERROR"));

        var path = Path.Combine(ExportRoot(), "exports", safeName);
        if (!System.IO.File.Exists(path))
            return NotFound(ApiResponse.Fail("导出文件不存在", "FILE_NOT_FOUND"));

        return PhysicalFile(path, "application/octet-stream", safeName);
    }

    private ObjectResult? Denied(int templateId)
    {
        if (apiKey.IsApiKey && !apiKey.CanAccessTemplate(templateId))
            return StatusCode(403, ApiResponse.Fail("该密钥无权调用此报表模板", "API_KEY_SCOPE_DENIED"));
        return null;
    }

    private string ExportRoot() =>
        Directory.GetCurrentDirectory();
}
