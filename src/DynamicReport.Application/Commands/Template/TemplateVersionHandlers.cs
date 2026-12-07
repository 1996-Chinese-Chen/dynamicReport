using System.Text.Json;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Template;

public record TemplateVersionItem(
    int Id, int Version, string? ChangeSummary, string? CreatedByName, DateTime CreatedAt);

public record GetTemplateVersionsQuery(int TemplateId)
    : IRequest<ApiResponse<List<TemplateVersionItem>>>;

public record GetTemplateVersionQuery(int VersionId)
    : IRequest<ApiResponse<TemplateVersionDetail>>;

public record TemplateVersionDetail(
    int Id, int TemplateId, int Version, string Snapshot, string? ChangeSummary, DateTime CreatedAt);

public record RollbackTemplateCommand(int TemplateId, int VersionId)
    : IRequest<ApiResponse<SaveTemplateResult>>;

public class GetTemplateVersionsHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetTemplateVersionsQuery, ApiResponse<List<TemplateVersionItem>>>
{
    public async Task<ApiResponse<List<TemplateVersionItem>>> Handle(
        GetTemplateVersionsQuery q, CancellationToken ct)
    {
        var list = await db.Db.Queryable<TemplateVersion>()
            .Where(v => v.TemplateId == q.TemplateId && v.TenantId == tenant.TenantId)
            .OrderBy(v => v.Version, OrderByType.Desc)
            .Take(100)
            .ToListAsync();

        var userIds = list.Where(v => v.CreatedBy.HasValue)
            .Select(v => v.CreatedBy!.Value).Distinct().ToList();
        var users = userIds.Count > 0
            ? (await db.Db.Queryable<AppUser>().Where(u => userIds.Contains(u.Id)).ToListAsync())
              .ToDictionary(u => u.Id, u => u.DisplayName ?? u.Username)
            : new Dictionary<int, string>();

        return ApiResponse<List<TemplateVersionItem>>.Ok(list.Select(v => new TemplateVersionItem(
            v.Id, v.Version, v.ChangeSummary,
            v.CreatedBy.HasValue ? users.GetValueOrDefault(v.CreatedBy.Value) : null,
            v.CreatedAt)).ToList());
    }
}

public class GetTemplateVersionHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetTemplateVersionQuery, ApiResponse<TemplateVersionDetail>>
{
    public async Task<ApiResponse<TemplateVersionDetail>> Handle(
        GetTemplateVersionQuery q, CancellationToken ct)
    {
        var v = await db.Db.Queryable<TemplateVersion>()
            .FirstAsync(x => x.Id == q.VersionId && x.TenantId == tenant.TenantId);
        if (v == null) return ApiResponse<TemplateVersionDetail>.Fail("版本不存在", "NOT_FOUND");

        return ApiResponse<TemplateVersionDetail>.Ok(new TemplateVersionDetail(
            v.Id, v.TemplateId, v.Version, v.Snapshot, v.ChangeSummary, v.CreatedAt));
    }
}

/// <summary>回滚：把历史快照重新保存成最新版本（不删除历史，可再次回滚）</summary>
public class RollbackTemplateHandler(
    IReportDbContext db, ICurrentTenant tenant, IMediator mediator)
    : IRequestHandler<RollbackTemplateCommand, ApiResponse<SaveTemplateResult>>
{
    public async Task<ApiResponse<SaveTemplateResult>> Handle(
        RollbackTemplateCommand cmd, CancellationToken ct)
    {
        var version = await db.Db.Queryable<TemplateVersion>()
            .FirstAsync(v => v.Id == cmd.VersionId && v.TemplateId == cmd.TemplateId &&
                             v.TenantId == tenant.TenantId);
        if (version == null) return ApiResponse<SaveTemplateResult>.Fail("版本不存在", "NOT_FOUND");

        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == cmd.TemplateId && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse<SaveTemplateResult>.Fail("模板不存在", "NOT_FOUND");

        try
        {
            using var doc = JsonDocument.Parse(version.Snapshot);
            var root = doc.RootElement;
            var t = root.GetProperty("template");

            string? S(string name) =>
                t.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

            var outputType = Enum.TryParse<OutputType>(S("OutputType"), true, out var ot) ? ot : OutputType.Table;

            var parameters = new List<TemplateParameterInput>();
            if (root.TryGetProperty("parameters", out var ps) && ps.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in ps.EnumerateArray())
                {
                    string? PS(string name) =>
                        p.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

                    parameters.Add(new TemplateParameterInput(
                        PS("ParamName") ?? "@p",
                        Enum.TryParse<ParameterType>(PS("ParamType"), true, out var pt) ? pt : ParameterType.String,
                        Enum.TryParse<ParameterSource>(PS("SourceType"), true, out var st) ? st : ParameterSource.External,
                        PS("DefaultValue"), PS("FixedValue"),
                        !p.TryGetProperty("IsRequired", out var req) || req.ValueKind != JsonValueKind.False,
                        PS("Description"), PS("DisplayName"), PS("ControlType") ?? "input",
                        PS("OptionsJson"), PS("OptionsSql")));
                }
            }

            return await mediator.Send(new SaveTemplateCommand(
                tpl.Id, S("Code") ?? tpl.Code, S("Name") ?? tpl.Name,
                t.TryGetProperty("DataSourceId", out var dse) ? dse.GetInt32() : tpl.DataSourceId,
                S("SqlContent") ?? tpl.SqlContent,
                S("Description"), S("Category"), outputType,
                S("SheetConfigs"), parameters, S("ChartConfig"),
                t.TryGetProperty("TimeoutSeconds", out var to) ? to.GetInt32() : tpl.TimeoutSeconds,
                t.TryGetProperty("MaxRows", out var mr) ? mr.GetInt32() : tpl.MaxRows,
                t.TryGetProperty("CacheSeconds", out var cs) ? cs.GetInt32() : tpl.CacheSeconds,
                S("PagingMode") ?? tpl.PagingMode,
                !t.TryGetProperty("IsPublic", out var ip) || ip.ValueKind != JsonValueKind.False,
                $"回滚到 v{version.Version}"), ct);
        }
        catch (Exception ex)
        {
            return ApiResponse<SaveTemplateResult>.Fail($"回滚失败：{ex.Message}", "ROLLBACK_ERROR");
        }
    }
}
