namespace DynamicReport.Api.Services;

/// <summary>
/// 定期清理过期的导出文件，避免 exports 目录无限增长。
/// 保留天数可用 Export:RetentionDays 配置（默认 7 天）。
/// </summary>
public sealed class ExportCleanupService(
    IConfiguration configuration, ILogger<ExportCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 启动后等一会儿再清理，避免和启动流程抢磁盘
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var dir = Path.Combine(Directory.GetCurrentDirectory(), "exports");
                if (Directory.Exists(dir))
                {
                    var days = Math.Max(1, configuration.GetValue<int?>("Export:RetentionDays") ?? 7);
                    var threshold = DateTime.Now.AddDays(-days);
                    var removed = 0;
                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        if (System.IO.File.GetLastWriteTime(file) >= threshold) continue;
                        System.IO.File.Delete(file);
                        removed++;
                    }
                    if (removed > 0)
                        logger.LogInformation("已清理 {Count} 个超过 {Days} 天的导出文件", removed, days);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "清理导出文件失败");
            }

            try { await Task.Delay(TimeSpan.FromHours(6), stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }
}
