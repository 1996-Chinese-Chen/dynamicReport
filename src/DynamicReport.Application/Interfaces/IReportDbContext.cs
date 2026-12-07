using System.Linq.Expressions;
using SqlSugar;

namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 系统数据库上下文接口
/// 暴露 SqlSugarClient 直接操作
/// </summary>
public interface IReportDbContext
{
    SqlSugarClient Db { get; }

    Task<int> InsertAsync<T>(T entity) where T : class, new();
    Task<int> InsertListAsync<T>(List<T> entities) where T : class, new();
    Task<int> UpdateAsync<T>(T entity) where T : class, new();
    Task<int> DeleteAsync<T>(int id) where T : class, new();
    Task<T?> GetByIdAsync<T>(int id) where T : class, new();
    Task<int> DeleteWhereAsync<T>(Expression<Func<T, bool>> predicate) where T : class, new();
}
