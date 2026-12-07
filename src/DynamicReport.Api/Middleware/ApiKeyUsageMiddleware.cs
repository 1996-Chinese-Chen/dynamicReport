using System.Diagnostics;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;

namespace DynamicReport.Api.Middleware;

/// <summary>
/// API Key 调用的限流与用量记录：
/// - 每分钟 QPS 限制（ICounterStore，内存或 Redis 共享）
/// - 每日调用配额（首次从 api_key_usages 汇总后写入计数器）
/// - 记录每次调用的状态码、耗时、模板，供用量统计页面展示
/// 作用于 /api/open 与 /mcp，不影响登录用户。
/// </summary>
public sealed class ApiKeyUsageMiddleware(RequestDelegate next, ILogger<ApiKeyUsageMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext ctx, ICurrentApiKey apiKey, ICurrentTenant tenant,
        IReportDbContext db, ICounterStore counters)
    {
        var tracked = ctx.Request.Path.StartsWithSegments("/api/open") ||
                      ctx.Request.Path.StartsWithSegments("/mcp");
        if (!apiKey.IsApiKey || !tracked)
        {
            await next(ctx);
            return;
        }

        var keyId = apiKey.ApiKeyId ?? 0;
        var now = DateTime.UtcNow;

        // ---- 每分钟限流（多实例共享同一计数） ----
        var qpsLimit = apiKey.RateLimitPerMinute > 0 ? apiKey.RateLimitPerMinute : 60;
        var qpsKey = $"apikey:qps:{keyId}:{now:yyyyMMddHHmm}";
        if (!await counters.TryAcquireAsync(qpsKey, qpsLimit, TimeSpan.FromMinutes(2)))
        {
            await WriteError(ctx, 429,
                $"调用过于频繁：每分钟最多 {qpsLimit} 次", "API_KEY_RATE_LIMITED");
            return;
        }

        // ---- 每日配额（计数器为空时先从数据库汇总校正一次） ----
        var dayKey = $"apikey:quota:{keyId}:{now:yyyyMMdd}";
        if (await counters.GetAsync(dayKey) == 0)
        {
            var start = now.Date;
            var scalar = await db.Db.Ado.GetScalarAsync(
                "select count(*) from api_key_usages where api_key_id = @id and created_at >= @start",
                new { id = keyId, start });
            var usedInDb = scalar == null || scalar is DBNull ? 0 : Convert.ToInt64(scalar);
            await counters.SetAsync(dayKey, usedInDb, TimeSpan.FromDays(2));
        }

        var usedToday = await counters.IncrementAsync(dayKey, TimeSpan.FromDays(2));
        if (apiKey.DailyQuota > 0 && usedToday > apiKey.DailyQuota)
        {
            await WriteError(ctx, 429,
                $"已达到今日调用上限 {apiKey.DailyQuota} 次，请明天再试或调整密钥配额",
                "API_KEY_DAILY_QUOTA_EXCEEDED");
            return;
        }

        // ---- 执行并记录用量 ----
        var sw = Stopwatch.StartNew();
        try
        {
            await next(ctx);
        }
        finally
        {
            sw.Stop();
            var templateId = ctx.Request.RouteValues.TryGetValue("templateId", out var tv)
                             && int.TryParse(tv?.ToString(), out var tid)
                ? tid
                : (int?)null;

            try
            {
                await db.Db.Ado.ExecuteCommandAsync(
                    """
                    insert into api_key_usages
                        (api_key_id, tenant_id, template_id, method, path, status_code, duration_ms, created_at)
                    values (@keyId, @tenantId, cast(@templateId as integer), @method, @path, @status, @ms, @now)
                    """,
                    new
                    {
                        keyId,
                        tenantId = tenant.TenantId ?? 0,
                        templateId,
                        method = ctx.Request.Method,
                        path = ctx.Request.Path.Value ?? "",
                        status = ctx.Response.StatusCode,
                        ms = (int)sw.ElapsedMilliseconds,
                        now = DateTime.UtcNow
                    });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "写入 API Key 用量记录失败");
            }
        }
    }

    private static async Task WriteError(HttpContext ctx, int status, string message, string code)
    {
        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(ApiResponse.Fail(message, code));
    }
}
