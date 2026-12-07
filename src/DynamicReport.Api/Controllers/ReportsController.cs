using DynamicReport.Application.Commands.Report;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize]
public class ReportsController(IMediator mediator, IDownloadTokenService downloadTokens) : ControllerBase
{
    [HttpPost("execute")]
    public async Task<IActionResult> Execute([FromBody] ExecuteReportCommand cmd, CancellationToken ct)
        => Ok(await mediator.Send(cmd, ct));

    /// <summary>预览 Excel 导出效果（按当前未保存的配置）</summary>
    [HttpPost("export-preview")]
    public async Task<IActionResult> ExportPreview([FromBody] PreviewExportCommand cmd, CancellationToken ct)
        => Ok(await mediator.Send(cmd, ct));

    // ================= 分享链接 =================

    [HttpPost("share")]
    public async Task<IActionResult> CreateShare([FromBody] CreateShareCommand cmd, CancellationToken ct)
        => Ok(await mediator.Send(cmd, ct));

    [HttpGet("shares")]
    public async Task<IActionResult> Shares([FromQuery] GetShareListQuery q, CancellationToken ct)
        => Ok(await mediator.Send(q, ct));

    [HttpDelete("shares/{id:int}")]
    public async Task<IActionResult> RevokeShare(int id, CancellationToken ct)
        => Ok(await mediator.Send(new RevokeShareCommand(id), ct));

    // ================= 审计 =================

    [HttpGet("audit/slow")]
    public async Task<IActionResult> Slow([FromQuery] GetSlowReportQuery q, CancellationToken ct)
        => Ok(await mediator.Send(q, ct));

    [HttpGet("audit/summary")]
    public async Task<IActionResult> AuditSummary([FromQuery] GetAuditSummaryQuery q, CancellationToken ct)
        => Ok(await mediator.Send(q, ct));

    [HttpPost("cache/clear/{templateId:int}")]
    public async Task<IActionResult> ClearCache(int templateId, CancellationToken ct)
        => Ok(await mediator.Send(new ClearReportCacheCommand(templateId), ct));

    /// <summary>
    /// 下载导出文件。
    /// 登录用户带 JWT 即可下载；第三方用签名链接 token 下载（短期有效）。
    /// 导出文件已移出 wwwroot，不能再通过静态地址直接访问。
    /// </summary>
    [HttpGet("download/{fileName}")]
    [AllowAnonymous]
    public IActionResult Download(string fileName, [FromQuery] string? token)
    {
        var safe = Path.GetFileName(fileName);
        if (safe.Length == 0 || !string.Equals(safe, fileName, StringComparison.Ordinal))
            return BadRequest(ApiResponse.Fail("非法的文件名", "VALIDATION_ERROR"));

        if (!string.IsNullOrWhiteSpace(token))
        {
            if (!downloadTokens.TryValidate(token, out var signed, out _) ||
                !string.Equals(signed, safe, StringComparison.Ordinal))
                return StatusCode(401, ApiResponse.Fail("下载链接无效或已过期", "DOWNLOAD_TOKEN_INVALID"));
        }
        else if (User.Identity?.IsAuthenticated != true)
        {
            return StatusCode(401, ApiResponse.Fail("请先登录或使用签名下载链接", "UNAUTHORIZED"));
        }

        var path = Path.Combine(Directory.GetCurrentDirectory(), "exports", safe);
        if (!System.IO.File.Exists(path))
            return NotFound(ApiResponse.Fail("导出文件不存在或已被清理", "FILE_NOT_FOUND"));

        var contentType = safe.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            ? "text/csv"
            : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        return PhysicalFile(path, contentType, safe);
    }
}
