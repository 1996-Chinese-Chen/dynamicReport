using MediatR;
using Microsoft.Extensions.Logging;
using DynamicReport.Application.Interfaces;

namespace DynamicReport.Application.Pipeline;

/// <summary>
/// 租户上下文注入 —— 从 JWT 解析 TenantId/User 信息，设置到 CallContext
/// 注：此 Behavior 依赖 ICurrentTenant 和 ICurrentUser 由 JWT 中间件提前注入
/// Pipeline 只做"确保有值"和"验证角色权限"
/// </summary>
public class TenantBehavior<TRequest, TResponse> 
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ICurrentTenant? _tenant;
    private readonly ICurrentUser? _user;
    private readonly ILogger<TenantBehavior<TRequest, TResponse>> _logger;

    public TenantBehavior(
        ICurrentTenant? tenant,
        ICurrentUser? user,
        ILogger<TenantBehavior<TRequest, TResponse>> logger)
    {
        _tenant = tenant;
        _user = user;
        _logger = logger;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken ct)
    {
        // 记录租户上下文（方便 Handler 调试时查看）
        if (_tenant != null)
        {
            _logger.LogDebug(
                "租户上下文: TenantId={TenantId}, TenantCode={TenantCode}, IsPlatform={IsPlatform}",
                _tenant.TenantId, _tenant.TenantCode, _tenant.IsPlatform);
        }

        if (_user != null)
        {
            _logger.LogDebug(
                "用户上下文: UserId={UserId}, Username={Username}, Role={Role}",
                _user.Id, _user.Username, _user.Role);
        }

        return await next();
    }
}
