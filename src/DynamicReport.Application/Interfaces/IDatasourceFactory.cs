using DynamicReport.Domain.Enums;

namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 业务数据库动态连接工厂
/// </summary>
public interface IDatasourceFactory
{
    /// <summary>根据数据源创建一个可执行 SQL 的连接</summary>
    /// <remarks>每次返回新实例，调用方负责 Dispose</remarks>
    ISqlConnection CreateConnection(DbType dbType, string connectionString);
}

/// <summary>
/// 业务数据库连接（封装 ADO.NET）
/// </summary>
public interface ISqlConnection : IAsyncDisposable, IDisposable
{
    /// <summary>执行查询，返回 DataTable（用 Dictionary 列表替代）</summary>
    Task<List<Dictionary<string, object?>>> QueryAsync(
        string sql,
        IEnumerable<SqlParam>? parameters = null,
        CancellationToken ct = default);

    /// <summary>
    /// 执行查询并返回行数控制结果。
    /// maxRows &gt; 0 时读取到上限即停止（流式读取，不把整表拉进内存）；
    /// timeoutSeconds &gt; 0 时设置命令超时。
    /// </summary>
    Task<SqlQueryResult> QueryResultAsync(
        string sql,
        IEnumerable<SqlParam>? parameters = null,
        int maxRows = 0,
        int timeoutSeconds = 0,
        CancellationToken ct = default);

    /// <summary>执行查询，只返回首行首列</summary>
    Task<object?> ExecuteScalarAsync(
        string sql,
        IEnumerable<SqlParam>? parameters = null,
        CancellationToken ct = default);
}

/// <summary>SQL 参数（ClrType 用于空值绑定，避免 PostgreSQL 无法推断参数类型）</summary>
public record SqlParam(string Name, object? Value, Type? ClrType = null);

/// <summary>查询结果（含是否因行数上限被截断）</summary>
public record SqlQueryResult(List<Dictionary<string, object?>> Rows, bool Truncated);
