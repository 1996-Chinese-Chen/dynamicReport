using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;

namespace DynamicReport.Application.Pipeline;

/// <summary>
/// 执行耗时监控 —— > 3s 自动 Warning
/// </summary>
public class PerformanceBehavior<TRequest, TResponse> 
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILogger<PerformanceBehavior<TRequest, TResponse>> _logger;
    private const int SlowThresholdMs = 3000;

    public PerformanceBehavior(ILogger<PerformanceBehavior<TRequest, TResponse>> logger)
        => _logger = logger;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var response = await next();
        sw.Stop();

        var elapsed = sw.ElapsedMilliseconds;
        var requestName = typeof(TRequest).Name;

        if (elapsed > SlowThresholdMs)
        {
            _logger.LogWarning(
                "⚠️ [SLOW] {RequestName} 耗时 {ElapsedMs}ms (阈值 {ThresholdMs}ms)",
                requestName, elapsed, SlowThresholdMs);
        }
        else
        {
            _logger.LogDebug(
                "⏱ {RequestName} 耗时 {ElapsedMs}ms",
                requestName, elapsed);
        }

        return response;
    }
}
