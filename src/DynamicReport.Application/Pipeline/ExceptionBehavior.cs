using MediatR;
using Microsoft.Extensions.Logging;
using DynamicReport.Application.Interfaces;

namespace DynamicReport.Application.Pipeline;

/// <summary>
/// 异常捕获 —— 最外层包 try-catch，确保任何异常都被记录
/// 注意：注册时必须在最外层（最后注册 = 最先执行 = 最外层 try-catch）
/// </summary>
public class ExceptionBehavior<TRequest, TResponse> 
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILogger<ExceptionBehavior<TRequest, TResponse>> _logger;

    public ExceptionBehavior(ILogger<ExceptionBehavior<TRequest, TResponse>> logger)
        => _logger = logger;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken ct)
    {
        var requestName = typeof(TRequest).Name;
        try
        {
            return await next();
        }
        catch (ValidationException)
        {
            // 业务校验异常，直接抛出让上层处理
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ [{RequestName}] 未处理异常: {Message}\n{StackTrace}",
                requestName, ex.Message, ex.StackTrace);
            throw new ApplicationException($"执行 {requestName} 时发生错误: {ex.Message}", ex);
        }
    }
}

/// <summary>自定义业务校验异常（ValidationBehavior 使用）</summary>
public class ValidationException : Exception
{
    public Dictionary<string, string[]>? Errors { get; }

    public ValidationException(Dictionary<string, string[]> errors)
        : base("请求参数校验失败")
    {
        Errors = errors;
    }

    public ValidationException(string message) : base(message) { }
}
