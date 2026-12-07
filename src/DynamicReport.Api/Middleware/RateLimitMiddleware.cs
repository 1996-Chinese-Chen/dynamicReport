using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace DynamicReport.Api.Middleware;

/// <summary>
/// 登录 / 分享 / MCP 的按来源 IP 固定窗口限流。
/// 次数从 Security:RateLimits 读取（未配置时用默认值）。
/// 计数走 ICounterStore：默认进程内存，配置 Redis 后多实例共享同一计数。
/// </summary>
public sealed class RateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private readonly (string Path, string Policy, int Limit)[] _rules;

    public RateLimitMiddleware(RequestDelegate next, IConfiguration config)
    {
        _next = next;
        _rules =
        [
            ("/api/auth/login", "login", Positive(config.GetValue("Security:RateLimits:LoginPerMinute", 10), 10)),
            ("/api/share", "share", Positive(config.GetValue("Security:RateLimits:SharePerMinute", 60), 60)),
            ("/mcp", "mcp", Positive(config.GetValue("Security:RateLimits:McpPerMinute", 120), 120))
        ];
    }

    public async Task InvokeAsync(HttpContext ctx, ICounterStore counters)
    {
        foreach (var rule in _rules)
        {
            if (!ctx.Request.Path.StartsWithSegments(rule.Path)) continue;

            var ip = ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "unknown";
            var bucket = DateTime.UtcNow.ToString("yyyyMMddHHmm");
            var key = $"rl:{rule.Policy}:{ip}:{bucket}";

            if (!await counters.TryAcquireAsync(key, rule.Limit, TimeSpan.FromMinutes(2)))
            {
                ctx.Response.Headers.RetryAfter = "60";
                ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await ctx.Response.WriteAsJsonAsync(
                    ApiResponse.Fail("请求过于频繁，请稍后再试", "RATE_LIMITED"));
                return;
            }
            break;
        }

        await _next(ctx);
    }

    /// <summary>配置成 0 或负数时回退默认值，避免误配置导致接口全被限流</summary>
    private static int Positive(int value, int fallback) => value > 0 ? value : fallback;
}
