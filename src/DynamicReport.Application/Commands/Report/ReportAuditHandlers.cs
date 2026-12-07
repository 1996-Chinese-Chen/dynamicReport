using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Report;

public record SlowReportItem(
    int TemplateId, string TemplateName, string TemplateCode,
    int ExecCount, double AvgMs, int MaxMs, int P95Ms, int ErrorCount,
    int? LastRowCount, DateTime? LastRunAt);

public record GetSlowReportQuery(int Days = 7, int Top = 20, int SlowThresholdMs = 1000)
    : IRequest<ApiResponse<List<SlowReportItem>>>;

public record AuditDailyPoint(string Date, int Count, int ErrorCount, double AvgMs);

public record AuditSummary(
    int TotalRuns, int SuccessRuns, int FailedRuns, int SlowRuns,
    double AvgMs, int MaxMs, List<AuditDailyPoint> Daily);

public record GetAuditSummaryQuery(int Days = 7, int SlowThresholdMs = 1000)
    : IRequest<ApiResponse<AuditSummary>>;

public record ClearReportCacheCommand(int TemplateId) : IRequest<ApiResponse>;

public class GetSlowReportHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetSlowReportQuery, ApiResponse<List<SlowReportItem>>>
{
    public async Task<ApiResponse<List<SlowReportItem>>> Handle(
        GetSlowReportQuery q, CancellationToken ct)
    {
        var days = Math.Clamp(q.Days, 1, 90);
        var since = DateTime.UtcNow.AddDays(-days);

        var logs = await db.Db.Queryable<ReportExecutionLog>()
            .Where(l => l.TenantId == tenant.TenantId && l.ExecutedAt >= since)
            .OrderBy(l => l.ExecutedAt, OrderByType.Desc)
            .Take(20000)
            .ToListAsync();

        var tplIds = logs.Select(l => l.TemplateId).Distinct().ToList();
        var templates = tplIds.Count > 0
            ? (await db.Db.Queryable<ReportTemplate>().Where(t => tplIds.Contains(t.Id)).ToListAsync())
              .ToDictionary(t => t.Id)
            : new Dictionary<int, ReportTemplate>();

        var items = logs
            .GroupBy(l => l.TemplateId)
            .Select(g =>
            {
                var times = g.Where(x => x.ExecutionTimeMs.HasValue)
                    .Select(x => x.ExecutionTimeMs!.Value).OrderBy(x => x).ToList();
                // 最近秩法 P95：ceil(n*0.95)-1（n=100 时为第 95 个，n=20 时为第 19 个）
                var p95 = times.Count == 0
                    ? 0
                    : times[Math.Min(times.Count - 1, (int)Math.Ceiling(times.Count * 0.95) - 1)];
                templates.TryGetValue(g.Key, out var tpl);
                return new SlowReportItem(
                    g.Key,
                    tpl?.Name ?? $"模板 #{g.Key}",
                    tpl?.Code ?? "",
                    g.Count(),
                    times.Count == 0 ? 0 : Math.Round(times.Average(), 1),
                    times.Count == 0 ? 0 : times.Max(),
                    p95,
                    g.Count(x => x.Status != ExecutionStatus.Success),
                    g.OrderByDescending(x => x.ExecutedAt).First().RowCount,
                    g.Max(x => x.ExecutedAt));
            })
            .OrderByDescending(x => x.AvgMs)
            .Take(Math.Clamp(q.Top, 1, 100))
            .ToList();

        return ApiResponse<List<SlowReportItem>>.Ok(items);
    }
}

public class GetAuditSummaryHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetAuditSummaryQuery, ApiResponse<AuditSummary>>
{
    public async Task<ApiResponse<AuditSummary>> Handle(
        GetAuditSummaryQuery q, CancellationToken ct)
    {
        var days = Math.Clamp(q.Days, 1, 90);
        var since = DateTime.UtcNow.AddDays(-days);

        var logs = await db.Db.Queryable<ReportExecutionLog>()
            .Where(l => l.TenantId == tenant.TenantId && l.ExecutedAt >= since)
            .OrderBy(l => l.ExecutedAt, OrderByType.Desc)
            .Take(20000)
            .ToListAsync();

        var times = logs.Where(l => l.ExecutionTimeMs.HasValue)
            .Select(l => l.ExecutionTimeMs!.Value).ToList();

        var daily = logs
            .GroupBy(l => l.ExecutedAt.ToLocalTime().ToString("yyyy-MM-dd"))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var ts = g.Where(x => x.ExecutionTimeMs.HasValue)
                    .Select(x => x.ExecutionTimeMs!.Value).ToList();
                return new AuditDailyPoint(g.Key, g.Count(),
                    g.Count(x => x.Status != ExecutionStatus.Success),
                    ts.Count == 0 ? 0 : Math.Round(ts.Average(), 1));
            })
            .ToList();

        return ApiResponse<AuditSummary>.Ok(new AuditSummary(
            logs.Count,
            logs.Count(l => l.Status == ExecutionStatus.Success),
            logs.Count(l => l.Status != ExecutionStatus.Success),
            times.Count(t => t >= q.SlowThresholdMs),
            times.Count == 0 ? 0 : Math.Round(times.Average(), 1),
            times.Count == 0 ? 0 : times.Max(),
            daily));
    }
}

/// <summary>清空某模板的查询缓存：递增缓存版本号，旧结果立即失效</summary>
public class ClearReportCacheHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<ClearReportCacheCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(ClearReportCacheCommand cmd, CancellationToken ct)
    {
        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == cmd.TemplateId && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse.Fail("模板不存在", "NOT_FOUND");

        tpl.CacheVersion += 1;
        await db.UpdateAsync(tpl);
        return ApiResponse.Ok();
    }
}
