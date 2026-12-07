using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using MediatR;
using SqlSugar;
using DbType = DynamicReport.Domain.Enums.DbType;
using MetadataType = DynamicReport.Domain.Enums.MetadataType;

namespace DynamicReport.Application.Commands.DataSource;

public record CreateDataSourceCommand(
    string Name, DbType DbType, string ConnectionString, string? Description = null)
    : IRequest<ApiResponse<CreateDataSourceResult>>;
public record CreateDataSourceResult(int Id, string Name);

public record UpdateDataSourceCommand(
    int Id, string Name, DbType DbType, string ConnectionString, string? Description = null)
    : IRequest<ApiResponse>;

public record DeleteDataSourceCommand(int Id) : IRequest<ApiResponse>;

public record GetDataSourceListQuery(
    int PageIndex = 1, int PageSize = 20, string? Keyword = null, DbType? DbType = null)
    : IRequest<ApiResponse<PagedResponse<DataSourceListItem>>>;
public record DataSourceListItem(
    int Id, string Name, DbType DbType, string? Description, bool IsActive,
    int MetadataCount, DateTime CreatedAt);

public record GetDataSourceDetailQuery(int Id)
    : IRequest<ApiResponse<DataSourceDetail>>;
public record DataSourceDetail(
    int Id, string Name, DbType DbType, string ConnectionStringMasked,
    string? Description, bool IsActive, DateTime CreatedAt, int MetadataCount);

public record TestConnectionCommand(DbType DbType, string ConnectionString)
    : IRequest<ApiResponse<TestConnectionResult>>;
public record TestConnectionResult(bool Success, string? ServerVersion = null, string? ErrorMessage = null);

public record RefreshMetadataCommand(int DataSourceId)
    : IRequest<ApiResponse<RefreshMetadataResult>>;
public record RefreshMetadataResult(int TableCount, int ViewCount, int FunctionCount, int ColumnCount, int ProcedureCount = 0);

public class CreateDataSourceHandler(
    IReportDbContext db, ICurrentTenant tenant, ICurrentUser user, ISecretProtector protector)
    : IRequestHandler<CreateDataSourceCommand, ApiResponse<CreateDataSourceResult>>
{
    public async Task<ApiResponse<CreateDataSourceResult>> Handle(CreateDataSourceCommand cmd, CancellationToken ct)
    {
        var entity = new Domain.Entities.DataSource
        {
            TenantId = tenant.TenantId!.Value, Name = cmd.Name, DbType = cmd.DbType,
            ConnectionString = protector.Encrypt(cmd.ConnectionString), Description = cmd.Description,
            IsActive = true, CreatedBy = user.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        await db.InsertAsync(entity);
        return ApiResponse<CreateDataSourceResult>.Ok(new CreateDataSourceResult(entity.Id, entity.Name));
    }
}

public class UpdateDataSourceHandler(IReportDbContext db, ICurrentTenant tenant, ISecretProtector protector)
    : IRequestHandler<UpdateDataSourceCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(UpdateDataSourceCommand cmd, CancellationToken ct)
    {
        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == cmd.Id && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse.Fail("数据源不存在", "NOT_FOUND");

        // 只更新明确提供的连接串：留空 / 占位符 / 回填的脱敏串都视为“不修改”，避免误清空密码
        var incoming = cmd.ConnectionString?.Trim();
        var connectionProvided = !string.IsNullOrWhiteSpace(incoming)
            && incoming != "__KEEP__"
            && !incoming.Contains("******");
        if (connectionProvided)
            ds.ConnectionString = protector.Encrypt(incoming!);

        ds.Name = cmd.Name; ds.DbType = cmd.DbType;
        ds.Description = cmd.Description;
        ds.UpdatedAt = DateTime.UtcNow;
        await db.UpdateAsync(ds);
        return ApiResponse.Ok();
    }
}

public class DeleteDataSourceHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<DeleteDataSourceCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(DeleteDataSourceCommand cmd, CancellationToken ct)
    {
        // 模板通过外键引用数据源，直接删会触发数据库约束错误
        var tplCount = await db.Db.Queryable<Domain.Entities.ReportTemplate>()
            .Where(t => t.DataSourceId == cmd.Id && t.TenantId == tenant.TenantId)
            .CountAsync();
        if (tplCount > 0)
            return ApiResponse.Fail($"该数据源下还有 {tplCount} 个报表模板，请先删除模板", "IN_USE");

        await db.DeleteWhereAsync<DataSourceMetadata>(m => m.DataSourceId == cmd.Id);
        await db.DeleteWhereAsync<Domain.Entities.DataSource>(d => d.Id == cmd.Id && d.TenantId == tenant.TenantId);
        return ApiResponse.Ok();
    }
}

public class GetDataSourceListHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetDataSourceListQuery, ApiResponse<PagedResponse<DataSourceListItem>>>
{
    public async Task<ApiResponse<PagedResponse<DataSourceListItem>>> Handle(GetDataSourceListQuery q, CancellationToken ct)
    {
        var total = await db.Db.Queryable<Domain.Entities.DataSource>()
            .Where(d => d.TenantId == tenant.TenantId)
            .WhereIF(!string.IsNullOrEmpty(q.Keyword), d => d.Name.Contains(q.Keyword!))
            .WhereIF(q.DbType.HasValue, d => d.DbType == q.DbType.Value)
            .CountAsync();

        var list = await db.Db.Queryable<Domain.Entities.DataSource>()
            .Where(d => d.TenantId == tenant.TenantId)
            .WhereIF(!string.IsNullOrEmpty(q.Keyword), d => d.Name.Contains(q.Keyword!))
            .WhereIF(q.DbType.HasValue, d => d.DbType == q.DbType.Value)
            .OrderByDescending(d => d.CreatedAt)
            .Skip((q.PageIndex - 1) * q.PageSize).Take(q.PageSize)
            .ToListAsync();

        var items = list.Select(d => new DataSourceListItem(
            d.Id, d.Name, d.DbType, d.Description, d.IsActive,
            db.Db.Queryable<DataSourceMetadata>().Count(m => m.DataSourceId == d.Id),
            d.CreatedAt)).ToList();

        return ApiResponse<PagedResponse<DataSourceListItem>>.Ok(
            new PagedResponse<DataSourceListItem>(items, total, q.PageIndex, q.PageSize,
                (int)Math.Ceiling((double)total / q.PageSize)), total);
    }
}

public class GetDataSourceDetailHandler(
    IReportDbContext db, ICurrentTenant tenant, ISecretProtector protector)
    : IRequestHandler<GetDataSourceDetailQuery, ApiResponse<DataSourceDetail>>
{
    public async Task<ApiResponse<DataSourceDetail>> Handle(GetDataSourceDetailQuery q, CancellationToken ct)
    {
        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == q.Id && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse<DataSourceDetail>.Fail("数据源不存在", "NOT_FOUND");

        // 先解密再脱敏，避免把密文直接回显
        var masked = System.Text.RegularExpressions.Regex.Replace(protector.Decrypt(ds.ConnectionString),
            "(?i)(password\\s*=\\s*)([^;]+)", "$1******");

        return ApiResponse<DataSourceDetail>.Ok(new DataSourceDetail(
            ds.Id, ds.Name, ds.DbType, masked, ds.Description, ds.IsActive, ds.CreatedAt,
            db.Db.Queryable<DataSourceMetadata>().Count(m => m.DataSourceId == ds.Id)));
    }
}

public class TestConnectionHandler(IDatasourceFactory factory)
    : IRequestHandler<TestConnectionCommand, ApiResponse<TestConnectionResult>>
{
    public async Task<ApiResponse<TestConnectionResult>> Handle(TestConnectionCommand cmd, CancellationToken ct)
    {
        try
        {
            using var conn = factory.CreateConnection(cmd.DbType, cmd.ConnectionString);
            var version = await conn.ExecuteScalarAsync(cmd.DbType switch
            {
                DbType.PostgreSql => "SELECT version()",
                DbType.MySql => "SELECT VERSION()",
                DbType.SqlServer => "SELECT @@VERSION",
                DbType.Oracle => "SELECT BANNER FROM v$version WHERE rownum = 1",
                DbType.Sqlite => "SELECT sqlite_version()",
                _ => "SELECT 1"
            });
            return ApiResponse<TestConnectionResult>.Ok(new TestConnectionResult(true, version?.ToString()));
        }
        catch (Exception ex)
        {
            return ApiResponse<TestConnectionResult>.Ok(new TestConnectionResult(false, ErrorMessage: ex.Message));
        }
    }
}

public class RefreshMetadataHandler(
    IReportDbContext db, ICurrentTenant tenant, IDatasourceFactory factory,
    DynamicReport.Application.Interfaces.ICacheService cache)
    : IRequestHandler<RefreshMetadataCommand, ApiResponse<RefreshMetadataResult>>
{
    public async Task<ApiResponse<RefreshMetadataResult>> Handle(RefreshMetadataCommand cmd, CancellationToken ct)
    {
        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == cmd.DataSourceId && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse<RefreshMetadataResult>.Fail("数据源不存在", "NOT_FOUND");

        // 刷新前先清掉缓存，保证下次读取拿到新的元数据
        cache.Remove($"meta:{tenant.TenantId}:{cmd.DataSourceId}");

        using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);
        await db.DeleteWhereAsync<DataSourceMetadata>(m => m.DataSourceId == ds.Id);

        var tables = await QueryObjectsAsync(conn, ds.DbType, "TABLE");
        var views = await QueryObjectsAsync(conn, ds.DbType, "VIEW");
        var functions = await QueryObjectsAsync(conn, ds.DbType, "FUNCTION");
        var procedures = await QueryObjectsAsync(conn, ds.DbType, "PROCEDURE");

        var metas = new List<DataSourceMetadata>();
        int columnCount = 0;
        foreach (var table in tables)
        {
            var cols = await QueryColumnsAsync(conn, ds.DbType, table);
            foreach (var c in cols)
            {
                metas.Add(new DataSourceMetadata
                {
                    TenantId = tenant.TenantId!.Value, DataSourceId = ds.Id,
                    MetadataType = MetadataType.Column, SchemaName = c.Schema,
                    ObjectName = table, ColumnName = c.Name, DataType = c.Type,
                    IsNullable = c.Nullable, ColumnKey = c.Key, Description = c.Comment,
                    CachedAt = DateTime.UtcNow
                });
                columnCount++;
            }
            metas.Add(new DataSourceMetadata
            {
                TenantId = tenant.TenantId!.Value, DataSourceId = ds.Id,
                MetadataType = MetadataType.Table, SchemaName = DefaultSchema(ds.DbType),
                ObjectName = table, CachedAt = DateTime.UtcNow
            });
        }
        // 视图 / 函数 / 存储过程也落库，编辑器里可直接插入使用
        foreach (var (kind, names) in new[]
                 {
                     (MetadataType.View, views),
                     (MetadataType.Function, functions),
                     (MetadataType.Procedure, procedures)
                 })
        {
            metas.AddRange(names.Select(n => new DataSourceMetadata
            {
                TenantId = tenant.TenantId!.Value, DataSourceId = ds.Id,
                MetadataType = kind, SchemaName = DefaultSchema(ds.DbType),
                ObjectName = n, CachedAt = DateTime.UtcNow
            }));
        }

        // 视图字段也缓存：SQL 编辑器里写 视图别名. 才能提示对应字段
        foreach (var view in views)
        {
            var cols = await QueryColumnsAsync(conn, ds.DbType, view);
            foreach (var c in cols)
            {
                metas.Add(new DataSourceMetadata
                {
                    TenantId = tenant.TenantId!.Value, DataSourceId = ds.Id,
                    MetadataType = MetadataType.Column, SchemaName = c.Schema,
                    ObjectName = view, ColumnName = c.Name, DataType = c.Type,
                    IsNullable = c.Nullable, ColumnKey = c.Key, Description = c.Comment,
                    CachedAt = DateTime.UtcNow
                });
            }
        }
        if (metas.Count > 0) await db.InsertListAsync(metas);

        return ApiResponse<RefreshMetadataResult>.Ok(
            new RefreshMetadataResult(tables.Count, views.Count, functions.Count, columnCount, procedures.Count));
    }

    private static async Task<List<string>> QueryObjectsAsync(ISqlConnection conn, DbType type, string kind)
    {
        var sql = kind switch
        {
            "TABLE" => type switch
            {
                DbType.PostgreSql => "SELECT tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY tablename",
                DbType.MySql => "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type='BASE TABLE'",
                DbType.SqlServer => "SELECT table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_schema='dbo'",
                DbType.Oracle => "SELECT table_name FROM user_tables ORDER BY table_name",
                DbType.Sqlite => "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name",
                _ => null
            },
            "VIEW" => type switch
            {
                DbType.PostgreSql => "SELECT viewname FROM pg_views WHERE schemaname NOT IN ('pg_catalog','information_schema')",
                DbType.MySql => "SELECT table_name FROM information_schema.views WHERE table_schema = DATABASE()",
                DbType.SqlServer => "SELECT table_name FROM information_schema.views WHERE table_schema='dbo'",
                DbType.Oracle => "SELECT view_name FROM user_views",
                DbType.Sqlite => "SELECT name FROM sqlite_master WHERE type='view'",
                _ => null
            },
            "FUNCTION" => type switch
            {
                DbType.PostgreSql => "SELECT DISTINCT proname FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname NOT IN ('pg_catalog','information_schema') AND p.prokind = 'f' ORDER BY proname",
                DbType.MySql => "SELECT routine_name FROM information_schema.routines WHERE routine_schema = DATABASE() AND routine_type='FUNCTION'",
                DbType.SqlServer => "SELECT name FROM sys.objects WHERE type IN ('FN','IF','TF','FS','FT') AND is_ms_shipped = 0 ORDER BY name",
                DbType.Oracle => "SELECT object_name FROM user_objects WHERE object_type = 'FUNCTION' ORDER BY object_name",
                _ => null
            },
            "PROCEDURE" => type switch
            {
                DbType.PostgreSql => "SELECT DISTINCT proname FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname NOT IN ('pg_catalog','information_schema') AND p.prokind = 'p' ORDER BY proname",
                DbType.MySql => "SELECT routine_name FROM information_schema.routines WHERE routine_schema = DATABASE() AND routine_type='PROCEDURE'",
                DbType.SqlServer => "SELECT name FROM sys.objects WHERE type = 'P' AND is_ms_shipped = 0 ORDER BY name",
                DbType.Oracle => "SELECT object_name FROM user_objects WHERE object_type = 'PROCEDURE' ORDER BY object_name",
                _ => null
            },
            _ => null
        };
        if (sql == null) return new List<string>();
        var rows = await conn.QueryAsync(sql);
        return rows.Select(r => r.Values.FirstOrDefault()?.ToString() ?? "")
            .Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
    }

    private static async Task<List<(string Schema, string Name, string Type, bool Nullable, string Key, string? Comment)>> QueryColumnsAsync(
        ISqlConnection conn, DbType type, string table)
    {
        var tbl = table.Contains('.') ? table.Split('.')[1] : table;
        var schema = DefaultSchema(type);

        // SQLite 没有 information_schema，也没有字段注释
        if (type == DbType.Sqlite)
        {
            var pragma = await conn.QueryAsync($"PRAGMA table_info(\"{tbl}\")");
            return pragma.Select(r => (
                Schema: schema,
                Name: r["name"]?.ToString() ?? "",
                Type: r["type"]?.ToString() ?? "",
                Nullable: r["notnull"]?.ToString() == "0",
                Key: r["pk"]?.ToString() is var pk && pk != "0" && !string.IsNullOrEmpty(pk) ? "PK" : "",
                Comment: (string?)null
            )).ToList();
        }

        var sql = type switch
        {
            DbType.PostgreSql => @"
                SELECT c.column_name, c.data_type, c.is_nullable,
                    (SELECT 'PK' FROM information_schema.table_constraints tc
                     JOIN information_schema.key_column_usage kcu ON tc.constraint_name = kcu.constraint_name
                     WHERE tc.table_name = c.table_name AND kcu.column_name = c.column_name
                       AND tc.constraint_type = 'PRIMARY KEY' LIMIT 1) as column_key,
                    (SELECT col_description(pc.oid, pa.attnum)
                     FROM pg_class pc
                     JOIN pg_namespace pn ON pn.oid = pc.relnamespace
                     JOIN pg_attribute pa ON pa.attrelid = pc.oid
                     WHERE pc.relname = c.table_name AND pn.nspname = c.table_schema
                       AND pa.attname = c.column_name LIMIT 1) as column_comment
                FROM information_schema.columns c WHERE c.table_name = @t ORDER BY c.ordinal_position",
            DbType.Oracle =>
                "SELECT column_name, data_type, nullable AS is_nullable, '' AS column_key, " +
                "(SELECT comments FROM user_col_comments uc WHERE uc.table_name = c.table_name " +
                " AND uc.column_name = c.column_name) AS column_comment " +
                "FROM user_tab_columns c WHERE table_name = @t ORDER BY column_id",
            DbType.MySql =>
                "SELECT column_name, data_type, is_nullable, column_key, column_comment " +
                "FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = @t ORDER BY ordinal_position",
            _ => "SELECT c.column_name, c.data_type, c.is_nullable, '' as column_key, " +
                 "(SELECT CAST(ep.value AS nvarchar(500)) FROM sys.extended_properties ep " +
                 " JOIN sys.columns sc ON sc.object_id = ep.major_id AND sc.column_id = ep.minor_id " +
                 " WHERE ep.name = 'MS_Description' AND sc.name = c.column_name " +
                 " AND OBJECT_NAME(ep.major_id) = c.table_name) as column_comment " +
                 "FROM information_schema.columns c WHERE c.table_name = @t ORDER BY c.ordinal_position"
        };
        var rows = await conn.QueryAsync(sql, new[] { new SqlParam("t", tbl) });
        return rows.Select(r =>
        {
            var isNullable = Col(r, "is_nullable")?.ToString();
            var key = Col(r, "column_key")?.ToString() ?? "";
            return (
                Schema: schema,
                Name: Col(r, "column_name")?.ToString() ?? "",
                Type: Col(r, "data_type")?.ToString() ?? "",
                Nullable: isNullable is "YES" or "Y" or "True" or "1",
                Key: key == "PRI" ? "PK" : key,
                Comment: Col(r, "column_comment")?.ToString()
            );
        }).ToList();
    }

    /// <summary>不同驱动返回的列名大小写不一致（MySQL / Oracle 多为大写），统一按忽略大小写取值</summary>
    private static object? Col(Dictionary<string, object?> row, string name)
    {
        if (row.TryGetValue(name, out var v)) return v;
        var key = row.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
        return key == null ? null : row[key];
    }

    private static string DefaultSchema(DbType type) => type switch
    {
        DbType.PostgreSql => "public",
        DbType.SqlServer => "dbo",
        DbType.Sqlite => "main",
        _ => ""
    };
}
