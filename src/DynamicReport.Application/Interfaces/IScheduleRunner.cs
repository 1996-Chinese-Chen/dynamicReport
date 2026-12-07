namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 执行一条定时报表任务（生成文件 + 按渠道推送），API 层实现。
/// </summary>
public interface IScheduleRunner
{
    Task<(bool Ok, string Message, string? DownloadUrl)> RunAsync(int scheduleId, CancellationToken ct);
}
