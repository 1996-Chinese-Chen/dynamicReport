using DynamicReport.Application.Interfaces;
using DomainDbType = DynamicReport.Domain.Enums.DbType;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace DynamicReport.Infrastructure.Persistence;

/// <summary>
/// 业务数据库动态连接工厂（原生 ADO.NET，支持所有主流数据库）
/// </summary>
public class DatasourceFactory(ISecretProtector protector) : IDatasourceFactory
{
    public ISqlConnection CreateConnection(DomainDbType dbType, string connectionString)
    {
        // 统一解密切点：运行 / 预览 / 导出 / 元数据 / 定时任务都从这里拿连接
        connectionString = protector.Decrypt(connectionString);
        connectionString = ResolvePlaceholders(connectionString);

        System.Data.Common.DbConnection conn = dbType switch
        {
            DomainDbType.PostgreSql => new NpgsqlConnection(connectionString),
            DomainDbType.MySql => new MySqlConnection(connectionString),
            DomainDbType.SqlServer => new SqlConnection(connectionString),
            DomainDbType.Oracle => new OracleConnection(connectionString),
            DomainDbType.Sqlite => new SqliteConnection(connectionString),
            DomainDbType.Dm => new NpgsqlConnection(connectionString),
            DomainDbType.Kingbase => new NpgsqlConnection(connectionString),
            _ => new NpgsqlConnection(connectionString)
        };
        return new AdoConnection(conn, dbType);
    }

    /// <summary>
    /// 把连接串中的 {PGHOST}/{PGPORT} 占位符替换为运行环境变量，
    /// 便于同一份种子数据在「本机运行」与「Docker Compose」中都能连到系统库同实例。
    /// </summary>
    private static string ResolvePlaceholders(string connectionString)
    {
        if (connectionString.IndexOf('{') < 0) return connectionString;

        var host = Environment.GetEnvironmentVariable("REPORT_PG_HOST") ?? "localhost";
        var port = Environment.GetEnvironmentVariable("REPORT_PG_PORT") ?? "5432";

        return connectionString
            .Replace("{PGHOST}", host, StringComparison.OrdinalIgnoreCase)
            .Replace("{PGPORT}", port, StringComparison.OrdinalIgnoreCase);
    }
}

public class AdoConnection : ISqlConnection
{
    private readonly System.Data.Common.DbConnection _conn;
    private readonly DomainDbType _dbType;
    public AdoConnection(System.Data.Common.DbConnection conn, DomainDbType dbType)
    {
        _conn = conn;
        _dbType = dbType;
    }

    public async Task<List<Dictionary<string, object?>>> QueryAsync(
        string sql, IEnumerable<SqlParam>? parameters = null, CancellationToken ct = default)
        => (await QueryResultAsync(sql, parameters, 0, 0, ct)).Rows;

    /// <summary>
    /// 流式读取结果：读满 maxRows 立即停止（Truncated=true），
    /// 适用于几百万行的生产报表，避免一次性把整表读进内存。
    /// </summary>
    public async Task<SqlQueryResult> QueryResultAsync(
        string sql, IEnumerable<SqlParam>? parameters = null,
        int maxRows = 0, int timeoutSeconds = 0, CancellationToken ct = default)
    {
        var rows = new List<Dictionary<string, object?>>();
        var truncated = false;

        using var cmd = CreateCommand(sql, parameters, timeoutSeconds);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (maxRows > 0 && rows.Count >= maxRows) { truncated = true; break; }

            var dict = new Dictionary<string, object?>();
            for (int i = 0; i < reader.FieldCount; i++)
                dict[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(dict);
        }
        return new SqlQueryResult(rows, truncated);
    }

    public Task<object?> ExecuteScalarAsync(
        string sql, IEnumerable<SqlParam>? parameters = null, CancellationToken ct = default)
    {
        using var cmd = CreateCommand(sql, parameters);
        var val = cmd.ExecuteScalar();
        return Task.FromResult(val == DBNull.Value ? null : val);
    }

    /// <summary>按驱动准备命令：Oracle 使用 :name 绑定变量，其余数据库使用 @name</summary>
    private System.Data.Common.DbCommand CreateCommand(
        string sql, IEnumerable<SqlParam>? parameters, int timeoutSeconds = 0)
    {
        EnsureOpen();
        var cmd = _conn.CreateCommand();
        sql = ConvertIdentifierQuotes(sql, _dbType);

        if (cmd is Oracle.ManagedDataAccess.Client.OracleCommand oracleCmd)
        {
            oracleCmd.BindByName = true;
            // 只替换真正的参数占位符，字符串常量 / 注释里的 @ 不做处理
            cmd.CommandText = DynamicReport.Application.Commands.Template
                .SqlParamExtractor.ReplaceBindVariablesForOracle(sql);
        }
        else
        {
            cmd.CommandText = sql;
        }

        if (timeoutSeconds > 0) cmd.CommandTimeout = timeoutSeconds;

        AddParameters(cmd, parameters);
        return cmd;
    }

    /// <summary>
    /// 编辑器统一用双引号引用表名和字段名；MySQL / SQL Server 在执行前转为各自方言。
    /// 只处理双引号标识符，单引号字符串、注释、已有反引号 / 方括号及 @参数均原样保留。
    /// </summary>
    private static string ConvertIdentifierQuotes(string sql, DomainDbType dbType)
    {
        if (dbType is not DomainDbType.MySql and not DomainDbType.SqlServer || !sql.Contains('"'))
            return sql;

        var sb = new System.Text.StringBuilder(sql.Length + 16);
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            var hasNext = i + 1 < sql.Length;
            var lineComment = (c == '-' && hasNext && sql[i + 1] == '-') ||
                              (dbType == DomainDbType.MySql && c == '#');
            var blockComment = c == '/' && hasNext && sql[i + 1] == '*';

            if (lineComment || blockComment)
            {
                var start = i;
                i += c == '#' ? 1 : 2;
                if (lineComment)
                {
                    while (i < sql.Length && sql[i] != '\n') i++;
                }
                else
                {
                    while (i + 1 < sql.Length && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                    i = Math.Min(sql.Length, i + 2);
                }
                sb.Append(sql, start, i - start);
                continue;
            }

            // 字符串和数据库原有的引用标识符不进入双引号转换
            if (c == '\'' || c == '`' || c == '[')
            {
                var start = i;
                var close = c == '[' ? ']' : c;
                i++;
                while (i < sql.Length)
                {
                    // MySQL 默认允许反斜杠转义字符串内容
                    if (dbType == DomainDbType.MySql && c == '\'' && sql[i] == '\\' && i + 1 < sql.Length)
                    {
                        i += 2;
                        continue;
                    }
                    if (sql[i] == close)
                    {
                        // ''、``、]] 分别是三种引用格式里的结束符转义
                        if (i + 1 < sql.Length && sql[i + 1] == close) { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                sb.Append(sql, start, i - start);
                continue;
            }

            if (c == '"')
            {
                var value = new System.Text.StringBuilder();
                var j = i + 1;
                var closed = false;
                while (j < sql.Length)
                {
                    if (sql[j] == '"')
                    {
                        if (j + 1 < sql.Length && sql[j + 1] == '"')
                        {
                            value.Append('"');
                            j += 2;
                            continue;
                        }
                        closed = true;
                        j++;
                        break;
                    }
                    value.Append(sql[j]);
                    j++;
                }

                // 未闭合的 SQL 交给数据库报错，不在转换阶段擅自删改
                if (!closed)
                {
                    sb.Append(sql, i, sql.Length - i);
                    break;
                }

                if (dbType == DomainDbType.MySql)
                    sb.Append('`').Append(value.ToString().Replace("`", "``")).Append('`');
                else
                    sb.Append('[').Append(value.ToString().Replace("]", "]]")).Append(']');
                i = j;
                continue;
            }

            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    /// <summary>绑定参数并显式声明 DbType，避免 PostgreSQL 把字符串推断为 jsonb / text</summary>
    private void AddParameters(System.Data.Common.DbCommand cmd, IEnumerable<SqlParam>? parameters)
    {
        if (parameters == null) return;

        // PostgreSQL / Oracle 对 date >= text 不做可靠的隐式转换，这里按值形态推断日期类型
        var needsDateCast = _conn is Npgsql.NpgsqlConnection or Oracle.ManagedDataAccess.Client.OracleConnection;

        foreach (var p in parameters)
        {
            var value = NormalizeValue(p.Value);

            // 日期形态字符串必须在赋 Value 之前转成 DateTime：
            // ODP.NET 会按首次赋值推断 OracleDbType，先给字符串后再改 DateTime 仍按 VARCHAR2 绑定
            if (needsDateCast && value is string dateStr && IsDateLike(dateStr, out _))
                value = DateTime.Parse(dateStr);

            var sp = cmd.CreateParameter();
            // 模板参数在库中统一存为 @Name，各驱动绑定变量一律用不带前缀的名字
            sp.ParameterName = p.Name.TrimStart('@', ':');
            sp.Value = value ?? DBNull.Value;

            // 空值必须带明确类型，否则 PostgreSQL 会报
            // “could not determine data type of parameter $1”，可选筛选条件都会踩到
            sp.DbType = value switch
            {
                null or DBNull => p.ClrType switch
                {
                    not null when p.ClrType == typeof(bool) => System.Data.DbType.Boolean,
                    not null when p.ClrType == typeof(int) => System.Data.DbType.Int32,
                    not null when p.ClrType == typeof(long) => System.Data.DbType.Int64,
                    not null when p.ClrType == typeof(decimal) => System.Data.DbType.Decimal,
                    not null when p.ClrType == typeof(double) => System.Data.DbType.Double,
                    not null when p.ClrType == typeof(DateTime) => System.Data.DbType.DateTime,
                    not null when p.ClrType == typeof(Guid) => System.Data.DbType.Guid,
                    _ => System.Data.DbType.String
                },
                string => System.Data.DbType.String,
                bool => System.Data.DbType.Boolean,
                byte => System.Data.DbType.Byte,
                short => System.Data.DbType.Int16,
                int => System.Data.DbType.Int32,
                long => System.Data.DbType.Int64,
                float => System.Data.DbType.Single,
                double => System.Data.DbType.Double,
                decimal => System.Data.DbType.Decimal,
                DateTime => System.Data.DbType.DateTime,
                DateOnly => System.Data.DbType.Date,
                TimeOnly => System.Data.DbType.Time,
                Guid => System.Data.DbType.Guid,
                _ => System.Data.DbType.String
            };

            cmd.Parameters.Add(sp);
        }
    }

    /// <summary>把 JsonElement 等外部值还原为 CLR 基础类型</summary>
    private static object? NormalizeValue(object? v)
    {
        // SqlClient / MySqlConnector 等驱动不接受 DateOnly，统一转 DateTime
        if (v is DateOnly dateOnly) return dateOnly.ToDateTime(TimeOnly.MinValue);

        if (v is System.Text.Json.JsonElement je)
        {
            return je.ValueKind switch
            {
                System.Text.Json.JsonValueKind.String => je.GetString(),
                System.Text.Json.JsonValueKind.Number =>
                    je.TryGetInt64(out var l) ? l
                    : je.TryGetDecimal(out var d) ? d
                    : je.GetDouble(),
                System.Text.Json.JsonValueKind.True => true,
                System.Text.Json.JsonValueKind.False => false,
                System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined => null,
                _ => je.GetRawText()
            };
        }
        return v;
    }

    private static bool IsDateLike(string s, out bool dateOnly)
    {
        dateOnly = false;
        if (s.Length == 10 && s[4] == '-' && s[7] == '-')
        {
            if (DateTime.TryParse(s, out _)) { dateOnly = true; return true; }
        }
        if (s.Length >= 16 && s[4] == '-' && s[7] == '-')
            return DateTime.TryParse(s, out _);
        return false;
    }

    public ValueTask DisposeAsync() { _conn.Dispose(); return ValueTask.CompletedTask; }
    public void Dispose() => _conn.Dispose();

    /// <summary>确保连接已打开（同一实例可多次查询）</summary>
    private void EnsureOpen()
    {
        if (_conn.State != System.Data.ConnectionState.Open)
            _conn.Open();
    }
}
