using System.Text.Json;
using DynamicReport.Application.Dtos;
using AppValidationException = DynamicReport.Application.Pipeline.ValidationException;

namespace DynamicReport.Api.Middleware;

/// <summary>
/// 全局异常中间件 —— 把任何未处理异常转换为统一 ApiResponse JSON
/// </summary>
public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger,
        IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (AppValidationException vex)
        {
            _logger.LogWarning("参数校验失败: {Path} {Errors}", context.Request.Path,
                JsonSerializer.Serialize(vex.Errors));

            var msg = vex.Errors == null || vex.Errors.Count == 0
                ? vex.Message
                : string.Join("；", vex.Errors.SelectMany(kv => kv.Value.Select(v => $"{kv.Key}: {v}")));

            await WriteAsync(context, 400, ApiResponse.Fail(msg, "VALIDATION_ERROR"));
        }
        catch (UnauthorizedAccessException uex)
        {
            _logger.LogWarning("权限不足: {Path} {Message}", context.Request.Path, uex.Message);
            await WriteAsync(context, 403, ApiResponse.Fail(uex.Message, "FORBIDDEN"));
        }
        catch (ApplicationException aex)
        {
            _logger.LogError(aex, "业务异常: {Path}", context.Request.Path);
            await WriteAsync(context, 500, ApiResponse.Fail(aex.Message, "APP_ERROR"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "未处理异常: {Path}", context.Request.Path);
            var msg = _env.IsDevelopment()
                ? $"{ex.GetType().Name}: {ex.Message}"
                : "服务器内部错误，请稍后重试";
            await WriteAsync(context, 500, ApiResponse.Fail(msg, "INTERNAL_ERROR"));
        }
    }

    private static async Task WriteAsync(HttpContext context, int statusCode, ApiResponse body)
    {
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, JsonOpts));
    }
}
