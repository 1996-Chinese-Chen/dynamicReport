using DynamicReport.Application.Commands.Schedule;
using DynamicReport.Application.Interfaces;

namespace DynamicReport.Api.Services;

/// <summary>
/// 定时报表调度器：每 30 秒扫描到期任务，逐个在独立 scope 中执行。
/// 先推进 next_run_at 再执行，避免同一任务被重复触发。
/// </summary>
public sealed class ReportSchedulerService(
    IServiceScopeFactory scopeFactory, ILogger<ReportSchedulerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IReportDbContext>();

                var now = DateTime.UtcNow;
                var due = await db.Db.Queryable<DynamicReport.Domain.Entities.ReportSchedule>()
                    .Where(s => s.IsActive && s.NextRunAt != null && s.NextRunAt <= now)
                    .ToListAsync(stoppingToken);

                foreach (var schedule in due)
                {
                    // 先算下一次并写回，防止本轮执行时间较长时被下一轮重复扫描
                    DateTime? next = null;
                    if (CronExpression.TryNext(schedule.Cron, schedule.TimeZone, now, out var n))
                        next = n;

                    await db.Db.Ado.ExecuteCommandAsync(
                        "update report_schedules set next_run_at = @next, updated_at = @now where id = @id",
                        new { next, now, id = schedule.Id }, stoppingToken);

                    using var runScope = scopeFactory.CreateScope();
                    var runner = runScope.ServiceProvider.GetRequiredService<IScheduleRunner>();
                    var (ok, message, _) = await runner.RunAsync(schedule.Id, stoppingToken);
                    if (!ok)
                        logger.LogWarning("定时任务 {Id}（{Name}）执行失败：{Message}", schedule.Id, schedule.Name, message);
                    else
                        logger.LogInformation("定时任务 {Id}（{Name}）执行成功：{Message}", schedule.Id, schedule.Name, message);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "定时报表扫描失败");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }
}
