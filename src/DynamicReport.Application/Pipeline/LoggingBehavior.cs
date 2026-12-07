using MediatR;
using Microsoft.Extensions.Logging;
using DynamicReport.Application.Interfaces;
using System.Text.Json;

namespace DynamicReport.Application.Pipeline;

/// <summary>
/// 请求进入/离开日志 —— 每条 MediatR 请求自动记录
/// </summary>
public class LoggingBehavior<TRequest, TResponse> 
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;
    private readonly ICurrentTenant? _tenant;
    private readonly ICurrentUser? _user;

    public LoggingBehavior(
        ILogger<LoggingBehavior<TRequest, TResponse>> logger,
        ICurrentTenant? tenant = null,
        ICurrentUser? user = null)
    {
        _logger = logger;
        _tenant = tenant;
        _user = user;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken ct)
    {
        var requestName = typeof(TRequest).Name;
        var tenantInfo = _tenant?.TenantId?.ToString() ?? "-";
        var userInfo = _user?.Id.ToString() ?? "-";

        // 进入日志
        _logger.LogInformation(
            "→ [{Tenant}:{User}] {RequestName}",
            tenantInfo, userInfo, requestName);

        try
        {
            var response = await next();

            // 离开日志（只记录 Response 类型，避免大对象）
            _logger.LogInformation(
                "← [{Tenant}:{User}] {RequestName} ✓ 完成",
                tenantInfo, userInfo, requestName);

            return response;
        }
        catch
        {
            _logger.LogWarning(
                "✗ [{Tenant}:{User}] {RequestName} ✗ 失败",
                tenantInfo, userInfo, requestName);
            throw;
        }
    }
}
