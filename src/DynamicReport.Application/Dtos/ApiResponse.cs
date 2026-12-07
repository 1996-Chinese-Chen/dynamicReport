namespace DynamicReport.Application.Dtos;

using System.Text.Json.Serialization;

/// <summary>
/// 统一 API 响应包装
/// </summary>
public record ApiResponse<T>(
    bool Success,
    T? Data,
    string? Message = null,
    string? ErrorCode = null,
    int TotalCount = 0)
{
    public static ApiResponse<T> Ok(T data) => new(true, data);
    public static ApiResponse<T> Ok(T data, int totalCount) => new(true, data, TotalCount: totalCount);
    public static ApiResponse<T> Fail(string message, string? errorCode = null) 
        => new(false, default, message, errorCode);
}

public record ApiResponse(
    bool Success,
    string? Message = null,
    string? ErrorCode = null)
{
    public static ApiResponse Ok() => new(true);
    public static ApiResponse Fail(string message, string? errorCode = null) 
        => new(false, message, errorCode);
}

/// <summary>分页请求基类</summary>
public record PagedRequest(int PageIndex = 1, int PageSize = 20);

/// <summary>分页响应</summary>
public record PagedResponse<T>(
    List<T> Items,
    // 前端与验证脚本统一使用 total
    [property: JsonPropertyName("total")] int TotalCount,
    int PageIndex,
    int PageSize,
    int PageCount);
