using System.Text.Json;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Schedule;

public record ScheduleListItem(
    int Id, string Name, int TemplateId, string TemplateName, string Cron, string CronText,
    string TimeZone, string Format, bool IsActive, DateTime? LastRunAt, DateTime? NextRunAt,
    string? LastStatus, string? LastError, string? ParametersJson, string? ChannelsJson);

public record GetScheduleListQuery : IRequest<ApiResponse<List<ScheduleListItem>>>;

public record SaveScheduleCommand(
    int? Id, int TemplateId, string Name, string Cron, string? TimeZone = null,
    string Format = "xlsx", string? ParametersJson = null, string? ChannelsJson = null,
    bool IsActive = true) : IRequest<ApiResponse<SaveScheduleResult>>;
public record SaveScheduleResult(int Id, DateTime? NextRunAt);

public record DeleteScheduleCommand(int Id) : IRequest<ApiResponse>;

public record RunScheduleNowCommand(int Id) : IRequest<ApiResponse<RunScheduleResult>>;
public record RunScheduleResult(bool Success, string Message, string? DownloadUrl);

public class GetScheduleListHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetScheduleListQuery, ApiResponse<List<ScheduleListItem>>>
{
    public async Task<ApiResponse<List<ScheduleListItem>>> Handle(GetScheduleListQuery q, CancellationToken ct)
    {
        if (tenant.TenantId == null)
            return ApiResponse<List<ScheduleListItem>>.Fail("需要租户上下文", "TENANT_REQUIRED");

        var list = await db.Db.Queryable<ReportSchedule>()
            .Where(s => s.TenantId == tenant.TenantId)
            .OrderByDescending(s => s.UpdatedAt)
            .ToListAsync();

        var ids = list.Select(s => s.TemplateId).Distinct().ToList();
        var names = ids.Count > 0
            ? (await db.Db.Queryable<ReportTemplate>()
                    .Where(t => ids.Contains(t.Id))
                    .ToListAsync())
              .ToDictionary(t => t.Id, t => t.Name)
            : new Dictionary<int, string>();

        var items = list.Select(s => new ScheduleListItem(
            s.Id, s.Name, s.TemplateId, names.GetValueOrDefault(s.TemplateId, $"#{s.TemplateId}"),
            s.Cron, CronExpression.Describe(s.Cron), s.TimeZone, s.Format, s.IsActive,
            s.LastRunAt, s.NextRunAt, s.LastStatus, s.LastError,
            s.ParametersJson, s.ChannelsJson)).ToList();

        return ApiResponse<List<ScheduleListItem>>.Ok(items);
    }
}

public class SaveScheduleHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<SaveScheduleCommand, ApiResponse<SaveScheduleResult>>
{
    public async Task<ApiResponse<SaveScheduleResult>> Handle(SaveScheduleCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null)
            return ApiResponse<SaveScheduleResult>.Fail("需要租户上下文", "TENANT_REQUIRED");
        if (string.IsNullOrWhiteSpace(cmd.Name))
            return ApiResponse<SaveScheduleResult>.Fail("请填写任务名称", "VALIDATION_ERROR");

        var template = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == cmd.TemplateId && t.TenantId == tenant.TenantId);
        if (template == null)
            return ApiResponse<SaveScheduleResult>.Fail("报表模板不存在", "NOT_FOUND");

        var timeZone = string.IsNullOrWhiteSpace(cmd.TimeZone) ? "Asia/Shanghai" : cmd.TimeZone.Trim();
        if (!CronExpression.Validate(cmd.Cron, timeZone))
            return ApiResponse<SaveScheduleResult>.Fail(
                "Cron 表达式不正确，格式为「分 时 日 月 周」，例如 0 8 * * *", "VALIDATION_ERROR");

        if (!string.IsNullOrWhiteSpace(cmd.ParametersJson) && !IsJsonObject(cmd.ParametersJson))
            return ApiResponse<SaveScheduleResult>.Fail("执行参数必须是 JSON 对象", "VALIDATION_ERROR");
        if (!string.IsNullOrWhiteSpace(cmd.ChannelsJson) && !IsJsonArray(cmd.ChannelsJson))
            return ApiResponse<SaveScheduleResult>.Fail("推送渠道必须是 JSON 数组", "VALIDATION_ERROR");

        var format = (cmd.Format ?? "xlsx").Trim().ToLowerInvariant();
        if (format is not ("xlsx" or "csv" or "json")) format = "xlsx";

        DateTime? next = null;
        if (cmd.IsActive && CronExpression.TryNext(cmd.Cron, timeZone, DateTime.UtcNow, out var n))
            next = n;

        ReportSchedule entity;
        if (cmd.Id is > 0)
        {
            entity = await db.Db.Queryable<ReportSchedule>()
                .FirstAsync(s => s.Id == cmd.Id.Value && s.TenantId == tenant.TenantId);
            if (entity == null) return ApiResponse<SaveScheduleResult>.Fail("任务不存在", "NOT_FOUND");
        }
        else
        {
            entity = new ReportSchedule
            {
                TenantId = tenant.TenantId.Value,
                CreatedBy = user.Id > 0 ? user.Id : null,
                CreatedAt = DateTime.UtcNow
            };
        }

        entity.TemplateId = cmd.TemplateId;
        entity.Name = cmd.Name.Trim();
        entity.Cron = cmd.Cron.Trim();
        entity.TimeZone = timeZone;
        entity.Format = format;
        entity.ParametersJson = string.IsNullOrWhiteSpace(cmd.ParametersJson) ? null : cmd.ParametersJson;
        entity.ChannelsJson = string.IsNullOrWhiteSpace(cmd.ChannelsJson) ? null : cmd.ChannelsJson;
        entity.IsActive = cmd.IsActive;
        entity.NextRunAt = next;
        entity.UpdatedAt = DateTime.UtcNow;

        if (entity.Id > 0) await db.UpdateAsync(entity);
        else await db.InsertAsync(entity);

        return ApiResponse<SaveScheduleResult>.Ok(new SaveScheduleResult(entity.Id, entity.NextRunAt));
    }

    private static bool IsJsonObject(string json)
    {
        try { using var doc = JsonDocument.Parse(json); return doc.RootElement.ValueKind == JsonValueKind.Object; }
        catch { return false; }
    }

    private static bool IsJsonArray(string json)
    {
        try { using var doc = JsonDocument.Parse(json); return doc.RootElement.ValueKind == JsonValueKind.Array; }
        catch { return false; }
    }
}

public class DeleteScheduleHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<DeleteScheduleCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(DeleteScheduleCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse.Fail("需要租户上下文", "TENANT_REQUIRED");
        var rows = await db.Db.Deleteable<ReportSchedule>()
            .Where(s => s.Id == cmd.Id && s.TenantId == tenant.TenantId)
            .ExecuteCommandAsync();
        return rows > 0 ? ApiResponse.Ok() : ApiResponse.Fail("任务不存在", "NOT_FOUND");
    }
}

public class RunScheduleNowHandler(
    IReportDbContext db, ICurrentTenant tenant, IScheduleRunner runner)
    : IRequestHandler<RunScheduleNowCommand, ApiResponse<RunScheduleResult>>
{
    public async Task<ApiResponse<RunScheduleResult>> Handle(RunScheduleNowCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse<RunScheduleResult>.Fail("需要租户上下文", "TENANT_REQUIRED");

        var exists = await db.Db.Queryable<ReportSchedule>()
            .AnyAsync(s => s.Id == cmd.Id && s.TenantId == tenant.TenantId);
        if (!exists) return ApiResponse<RunScheduleResult>.Fail("任务不存在", "NOT_FOUND");

        var (ok, message, url) = await runner.RunAsync(cmd.Id, ct);
        return ok
            ? ApiResponse<RunScheduleResult>.Ok(new RunScheduleResult(true, message, url))
            : ApiResponse<RunScheduleResult>.Fail(message, "SCHEDULE_RUN_FAILED");
    }
}
