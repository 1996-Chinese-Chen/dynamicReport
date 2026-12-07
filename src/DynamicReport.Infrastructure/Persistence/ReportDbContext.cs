using System.Linq.Expressions;
using System.Text.RegularExpressions;
using DynamicReport.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using SqlSugar;

namespace DynamicReport.Infrastructure.Persistence;

/// <summary>
/// 系统数据库上下文（PostgreSQL + SqlSugar）
/// </summary>
public class ReportDbContext : IReportDbContext
{
    public SqlSugarClient Db { get; }

    public ReportDbContext(IConfiguration configuration)
    {
        var connStr = configuration.GetConnectionString("Default")
            ?? "Host=localhost;Port=5432;Database=report_system;Username=report;Password=report123";

        Db = new SqlSugarClient(new ConnectionConfig
        {
            ConnectionString = connStr,
            DbType = SqlSugar.DbType.PostgreSQL,
            IsAutoCloseConnection = true,
            InitKeyType = InitKeyType.Attribute,
            ConfigureExternalServices = new ConfigureExternalServices
            {
                EntityService = (prop, column) =>
                {
                    // 忽略只读（计算）属性
                    if (!prop.CanWrite) { column.IsIgnore = true; return; }
                    // 忽略导航属性（引用类型，非 string）
                    var type = prop.PropertyType;
                    if (type != typeof(string) && !type.IsValueType && Nullable.GetUnderlyingType(type) == null)
                    {
                        column.IsIgnore = true; return;
                    }
                    var underlying = Nullable.GetUnderlyingType(type);
                    if (underlying != null && underlying != typeof(string) && !underlying.IsValueType)
                    {
                        column.IsIgnore = true; return;
                    }
                    // 自动识别主键 + 自增
                    if (prop.Name == "Id" || prop.GetCustomAttributes(false).Any(a => a.GetType().Name == "KeyAttribute"))
                    {
                        column.IsPrimarykey = true;
                        if (prop.PropertyType == typeof(int) || prop.PropertyType == typeof(long))
                            column.IsIdentity = true;
                    }

                    // 优先使用实体上的 [Column("xxx")]，否则按 PascalCase 自动转 snake_case
                    var explicitName = ReadAttributeName(prop, "ColumnAttribute");
                    column.DbColumnName = !string.IsNullOrWhiteSpace(explicitName)
                        ? explicitName!
                        : ToSnakeCase(prop.Name);
                }
            }
        });
    }

    /// <summary>读取 DataAnnotations 的 Name 属性（TableAttribute / ColumnAttribute）</summary>
    private static string? ReadAttributeName(System.Reflection.MemberInfo member, string attributeTypeName)
    {
        var attr = member.GetCustomAttributes(false)
            .FirstOrDefault(a => a.GetType().Name == attributeTypeName);
        if (attr == null) return null;
        return attr.GetType().GetProperty("Name")?.GetValue(attr) as string;
    }

    private static string ToSnakeCase(string name)
    {
        return Regex.Replace(name, "([a-z0-9])([A-Z])", "$1_$2").ToLower();
    }

    public async Task<int> InsertAsync<T>(T entity) where T : class, new()
    {
        var identity = await Db.Insertable(entity).ExecuteReturnIdentityAsync();

        // 回填自增主键，供上层继续使用（如创建租户后写管理员）
        var prop = typeof(T).GetProperty("Id");
        if (prop is { CanWrite: true })
        {
            try { prop.SetValue(entity, Convert.ChangeType(identity, prop.PropertyType)); }
            catch { /* 类型不匹配时忽略 */ }
        }

        return identity > 0 ? 1 : 0;
    }

    public async Task<int> InsertListAsync<T>(List<T> entities) where T : class, new()
        => await Db.Insertable(entities).ExecuteCommandAsync();

    public async Task<int> UpdateAsync<T>(T entity) where T : class, new()
        => await Db.Updateable(entity).ExecuteCommandAsync();

    public async Task<int> DeleteAsync<T>(int id) where T : class, new()
        => await Db.Deleteable<T>().In(id).ExecuteCommandAsync();

    public async Task<T?> GetByIdAsync<T>(int id) where T : class, new()
        => await Db.Queryable<T>().In(id).FirstAsync();

    public async Task<int> DeleteWhereAsync<T>(Expression<Func<T, bool>> predicate) where T : class, new()
        => await Db.Deleteable<T>().Where(predicate).ExecuteCommandAsync();
}
