using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.DataSource;

// ============ 元数据树（前端 SQL 编辑器用） ============

public record GetMetadataTreeQuery(int DataSourceId, string? Keyword = null)
    : IRequest<ApiResponse<MetadataTreeResult>>;

public record MetadataTreeResult(
    int DataSourceId,
    List<MetadataTable> Tables,
    List<string> Views,
    List<string> Functions,
    int TableCount,
    int ViewCount,
    int FunctionCount,
    int ColumnCount,
    List<string>? Procedures = null,
    int ProcedureCount = 0,
    List<MetadataTable>? ViewTables = null);

public record MetadataTable(string Name, string? Schema, List<MetadataColumn> Columns);

public record MetadataColumn(string Name, string? DataType, bool IsNullable, bool IsPrimaryKey, string? Comment = null);

public class GetMetadataTreeHandler(
    IReportDbContext db, ICurrentTenant tenant, DynamicReport.Application.Interfaces.ICacheService cache)
    : IRequestHandler<GetMetadataTreeQuery, ApiResponse<MetadataTreeResult>>
{
    public async Task<ApiResponse<MetadataTreeResult>> Handle(GetMetadataTreeQuery q, CancellationToken ct)
    {
        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == q.DataSourceId && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse<MetadataTreeResult>.Fail("数据源不存在", "NOT_FOUND");

        // 元数据变化很少，整棵树缓存 10 分钟，避免每次打开模板编辑页都扫几千行
        var cacheKey = $"meta:{tenant.TenantId}:{q.DataSourceId}";
        if (string.IsNullOrWhiteSpace(q.Keyword))
        {
            var cached = cache.Get<MetadataTreeResult>(cacheKey);
            if (cached != null) return ApiResponse<MetadataTreeResult>.Ok(cached);
        }

        var all = await db.Db.Queryable<Domain.Entities.DataSourceMetadata>()
            .Where(m => m.DataSourceId == q.DataSourceId)
            .ToListAsync();

        var tables = all.Where(m => m.MetadataType == MetadataType.Table)
            .Select(m => m.ObjectName).Distinct().OrderBy(x => x).ToList();
        var views = all.Where(m => m.MetadataType == MetadataType.View)
            .Select(m => m.ObjectName).Distinct().OrderBy(x => x).ToList();
        var funcs = all.Where(m => m.MetadataType == MetadataType.Function)
            .Select(m => m.ObjectName).Distinct().OrderBy(x => x).ToList();
        var procs = all.Where(m => m.MetadataType == MetadataType.Procedure)
            .Select(m => m.ObjectName).Distinct().OrderBy(x => x).ToList();

        var cols = all.Where(m => m.MetadataType == MetadataType.Column).ToList();

        if (!string.IsNullOrWhiteSpace(q.Keyword))
        {
            var kw = q.Keyword.Trim();
            tables = tables.Where(t => t.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
            views = views.Where(v => v.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
            funcs = funcs.Where(f => f.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
            procs = procs.Where(p => p.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var tableSet = tables.ToHashSet();
        var result = tables.Select(t => new MetadataTable(
            t,
            cols.FirstOrDefault(c => c.ObjectName == t)?.SchemaName,
            cols.Where(c => c.ObjectName == t)
                .Select(c => new MetadataColumn(
                    c.ColumnName ?? "",
                    c.DataType,
                    c.IsNullable ?? false,
                    !string.IsNullOrEmpty(c.ColumnKey),
                    string.IsNullOrWhiteSpace(c.Description) ? null : c.Description))
                .OrderBy(c => c.Name)
                .ToList()
        )).ToList();

        // 视图也带上字段，SQL 编辑器里写 视图别名. 才能提示对应字段
        var viewTables = views.Select(v => new MetadataTable(
            v,
            cols.FirstOrDefault(c => c.ObjectName == v)?.SchemaName,
            cols.Where(c => c.ObjectName == v)
                .Select(c => new MetadataColumn(
                    c.ColumnName ?? "",
                    c.DataType,
                    c.IsNullable ?? false,
                    !string.IsNullOrEmpty(c.ColumnKey),
                    string.IsNullOrWhiteSpace(c.Description) ? null : c.Description))
                .OrderBy(c => c.Name)
                .ToList()
        )).ToList();

        var tree = new MetadataTreeResult(
            q.DataSourceId, result, views, funcs,
            tables.Count, views.Count, funcs.Count,
            cols.Count(c => tableSet.Contains(c.ObjectName)),
            procs, procs.Count, viewTables);

        if (string.IsNullOrWhiteSpace(q.Keyword))
            cache.Set(cacheKey, tree, TimeSpan.FromMinutes(10));

        return ApiResponse<MetadataTreeResult>.Ok(tree);
    }
}
