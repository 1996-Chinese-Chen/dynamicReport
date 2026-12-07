using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Report;

public record ExecuteReportCommand(
    string? TemplateCode, int? TemplateId,
    Dictionary<string, object?>? Parameters = null,
    int PageSize = 0, int PageIndex = 1,
    string OutputFormat = "Json")
    : IRequest<ApiResponse<ReportRunResult>>;

/// <summary>
/// 执行报表：负责权限校验、审计日志，真正的执行/缓存/分页/导出交给 IReportRunner
/// </summary>
public class ExecuteReportHandler(
    IReportDbContext db, ICurrentTenant tenant, ICurrentUser user, ICurrentApiKey apiKey,
    IReportRunner runner)
    : IRequestHandler<ExecuteReportCommand, ApiResponse<ReportRunResult>>
{
    public async Task<ApiResponse<ReportRunResult>> Handle(ExecuteReportCommand cmd, CancellationToken ct)
    {
        var tpl = cmd.TemplateId.HasValue
            ? await db.Db.Queryable<ReportTemplate>()
                .FirstAsync(t => t.Id == cmd.TemplateId.Value && t.TenantId == tenant.TenantId && t.IsActive)
            : await db.Db.Queryable<ReportTemplate>()
                .FirstAsync(t => t.Code == cmd.TemplateCode && t.TenantId == tenant.TenantId && t.IsActive);

        if (tpl == null) return ApiResponse<ReportRunResult>.Fail("模板不存在或已停用", "TEMPLATE_NOT_FOUND");

        // API Key 只能调用被授权的模板，避免越权读取其他报表数据
        if (apiKey.IsApiKey && !apiKey.CanAccessTemplate(tpl.Id))
            return ApiResponse<ReportRunResult>.Fail("该密钥无权调用此报表模板", "API_KEY_SCOPE_DENIED");

        var isExport = cmd.OutputFormat.Equals("Excel", StringComparison.OrdinalIgnoreCase) ||
                       cmd.OutputFormat.Equals("Csv", StringComparison.OrdinalIgnoreCase);

        var privileged = user.Role is UserRole.SuperAdmin or UserRole.TenantAdmin;
        ReportTemplatePermission? permission = null;

        if (!privileged && !apiKey.IsApiKey)
        {
            permission = await db.Db.Queryable<ReportTemplatePermission>()
                .FirstAsync(p => p.TemplateId == tpl.Id && p.UserId == user.Id &&
                                 p.TenantId == tenant.TenantId);

            // 私有报表必须显式授权；公开报表对租户内成员可见
            if (permission == null && !tpl.IsPublic)
                return ApiResponse<ReportRunResult>.Fail("该报表未授权给你，请联系管理员开通权限", "REPORT_FORBIDDEN");

            if (permission is { CanRun: false })
                return ApiResponse<ReportRunResult>.Fail("你只有查看权限，不能执行该报表", "REPORT_RUN_DENIED");
            if (isExport && permission is { CanExport: false })
                return ApiResponse<ReportRunResult>.Fail("你没有被授权导出该报表", "REPORT_EXPORT_DENIED");
        }

        var result = await runner.RunAsync(new ReportRunOptions(
            tpl.Id, tenant.TenantId!.Value, cmd.Parameters,
            cmd.PageSize, cmd.PageIndex, cmd.OutputFormat,
            UserId: user.Id,
            UserName: user.DisplayName ?? user.Username,
            UserEmail: user.Email), ct);

        await LogExecutionAsync(tpl.Id, cmd, result, isExport ? cmd.OutputFormat : "Json");
        return result;
    }

    private async Task LogExecutionAsync(
        int templateId, ExecuteReportCommand cmd, ApiResponse<ReportRunResult> result, string format)
    {
        try
        {
            var log = new ReportExecutionLog
            {
                TenantId = tenant.TenantId!.Value,
                TemplateId = templateId,
                ExecutedBy = apiKey.IsApiKey ? null : user.Id,
                ExecutedParams = System.Text.Json.JsonSerializer.Serialize(cmd.Parameters ?? new()),
                RowCount = result.Data?.TotalCount ?? 0,
                ExecutionTimeMs = result.Data?.ExecutionTimeMs ?? 0,
                OutputFormat = format,
                Status = result.Success ? ExecutionStatus.Success : ExecutionStatus.Failed,
                ErrorMessage = result.Success ? null : result.Message,
                ExecutedAt = DateTime.UtcNow
            };
            await db.InsertAsync(log);
        }
        catch { /* 审计日志失败不影响报表返回 */ }
    }
}
