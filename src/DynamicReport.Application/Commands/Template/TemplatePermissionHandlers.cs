using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Template;

public record TemplatePermissionItem(
    int Id, int UserId, string Username, string? DisplayName,
    bool CanRun, bool CanExport, DateTime CreatedAt);

public record TemplatePermissionView(
    int TemplateId, bool IsPublic, List<TemplatePermissionItem> Items);

public record GetTemplatePermissionsQuery(int TemplateId)
    : IRequest<ApiResponse<TemplatePermissionView>>;

public record GrantTemplatePermissionCommand(
    int TemplateId, int UserId, bool CanRun = true, bool CanExport = true)
    : IRequest<ApiResponse>;

public record RevokeTemplatePermissionCommand(int TemplateId, int UserId)
    : IRequest<ApiResponse>;

public record SetTemplatePublicCommand(int TemplateId, bool IsPublic)
    : IRequest<ApiResponse>;

public record ParameterOption(string Label, string Value);

public record GetParameterOptionsQuery(
    int TemplateId, string ParamName, Dictionary<string, object?>? Parameters = null)
    : IRequest<ApiResponse<List<ParameterOption>>>;

public class GetTemplatePermissionsHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetTemplatePermissionsQuery, ApiResponse<TemplatePermissionView>>
{
    public async Task<ApiResponse<TemplatePermissionView>> Handle(
        GetTemplatePermissionsQuery q, CancellationToken ct)
    {
        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == q.TemplateId && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse<TemplatePermissionView>.Fail("模板不存在", "NOT_FOUND");

        var rows = await db.Db.Queryable<ReportTemplatePermission>()
            .Where(p => p.TemplateId == q.TemplateId && p.TenantId == tenant.TenantId)
            .ToListAsync();

        var userIds = rows.Select(p => p.UserId).ToList();
        var users = userIds.Count > 0
            ? (await db.Db.Queryable<AppUser>().Where(u => userIds.Contains(u.Id)).ToListAsync())
              .ToDictionary(u => u.Id)
            : new Dictionary<int, AppUser>();

        var items = rows.Select(p =>
        {
            users.TryGetValue(p.UserId, out var u);
            return new TemplatePermissionItem(
                p.Id, p.UserId, u?.Username ?? $"#{p.UserId}", u?.DisplayName,
                p.CanRun, p.CanExport, p.CreatedAt);
        }).ToList();

        return ApiResponse<TemplatePermissionView>.Ok(
            new TemplatePermissionView(q.TemplateId, tpl.IsPublic, items));
    }
}

public class GrantTemplatePermissionHandler(
    IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<GrantTemplatePermissionCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(GrantTemplatePermissionCommand cmd, CancellationToken ct)
    {
        if (user.Role is not (UserRole.SuperAdmin or UserRole.TenantAdmin))
            return ApiResponse.Fail("只有管理员可以分配报表权限", "FORBIDDEN");

        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == cmd.TemplateId && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse.Fail("模板不存在", "NOT_FOUND");

        var target = await db.Db.Queryable<AppUser>()
            .FirstAsync(u => u.Id == cmd.UserId && u.TenantId == tenant.TenantId);
        if (target == null) return ApiResponse.Fail("成员不存在或不属于当前租户", "USER_NOT_FOUND");

        var existing = await db.Db.Queryable<ReportTemplatePermission>()
            .FirstAsync(p => p.TemplateId == cmd.TemplateId && p.UserId == cmd.UserId);
        if (existing == null)
        {
            await db.InsertAsync(new ReportTemplatePermission
            {
                TenantId = tenant.TenantId!.Value, TemplateId = cmd.TemplateId,
                UserId = cmd.UserId, CanRun = cmd.CanRun, CanExport = cmd.CanExport,
                CreatedAt = DateTime.UtcNow
            });
        }
        else
        {
            existing.CanRun = cmd.CanRun;
            existing.CanExport = cmd.CanExport;
            await db.UpdateAsync(existing);
        }
        return ApiResponse.Ok();
    }
}

public class RevokeTemplatePermissionHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<RevokeTemplatePermissionCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(RevokeTemplatePermissionCommand cmd, CancellationToken ct)
    {
        if (user.Role is not (UserRole.SuperAdmin or UserRole.TenantAdmin))
            return ApiResponse.Fail("只有管理员可以收回报表权限", "FORBIDDEN");

        await db.Db.Deleteable<ReportTemplatePermission>()
            .Where(p => p.TemplateId == cmd.TemplateId && p.UserId == cmd.UserId &&
                        p.TenantId == tenant.TenantId)
            .ExecuteCommandAsync();
        return ApiResponse.Ok();
    }
}

public class SetTemplatePublicHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<SetTemplatePublicCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(SetTemplatePublicCommand cmd, CancellationToken ct)
    {
        if (user.Role is not (UserRole.SuperAdmin or UserRole.TenantAdmin))
            return ApiResponse.Fail("只有管理员可以修改报表可见范围", "FORBIDDEN");

        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == cmd.TemplateId && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse.Fail("模板不存在", "NOT_FOUND");

        tpl.IsPublic = cmd.IsPublic;
        tpl.UpdatedAt = DateTime.UtcNow;
        await db.UpdateAsync(tpl);
        return ApiResponse.Ok();
    }
}

/// <summary>动态下拉选项：执行参数上配置的选项 SQL，返回 label / value</summary>
public class GetParameterOptionsHandler(
    IReportDbContext db, ICurrentTenant tenant, IDatasourceFactory factory)
    : IRequestHandler<GetParameterOptionsQuery, ApiResponse<List<ParameterOption>>>
{
    public async Task<ApiResponse<List<ParameterOption>>> Handle(
        GetParameterOptionsQuery q, CancellationToken ct)
    {
        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == q.TemplateId && t.TenantId == tenant.TenantId);
        if (tpl == null) return ApiResponse<List<ParameterOption>>.Fail("模板不存在", "NOT_FOUND");

        var name = q.ParamName.StartsWith('@') ? q.ParamName : "@" + q.ParamName;
        var def = await db.Db.Queryable<TemplateParameter>()
            .FirstAsync(p => p.TemplateId == tpl.Id && p.ParamName == name);

        var options = new List<ParameterOption>();
        if (!string.IsNullOrWhiteSpace(def?.OptionsSql))
        {
            var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
                .FirstAsync(d => d.Id == tpl.DataSourceId && d.TenantId == tenant.TenantId);
            if (ds == null) return ApiResponse<List<ParameterOption>>.Fail("数据源不存在", "DATASOURCE_NOT_FOUND");

            try
            {
                var parameters = (q.Parameters ?? new Dictionary<string, object?>())
                    .Select(p => new SqlParam(p.Key.TrimStart('@'), p.Value)).ToList();
                using var conn = factory.CreateConnection(ds.DbType, ds.ConnectionString);
                var rows = (await conn.QueryResultAsync(def.OptionsSql!, parameters, 500, tpl.TimeoutSeconds, ct)).Rows;

                foreach (var row in rows)
                {
                    var labelKey = row.Keys.FirstOrDefault(k => k.Equals("label", StringComparison.OrdinalIgnoreCase))
                                   ?? row.Keys.ElementAtOrDefault(1) ?? row.Keys.FirstOrDefault();
                    var valueKey = row.Keys.FirstOrDefault(k => k.Equals("value", StringComparison.OrdinalIgnoreCase))
                                   ?? row.Keys.FirstOrDefault();
                    if (labelKey == null || valueKey == null) continue;

                    var label = row.GetValueOrDefault(labelKey)?.ToString() ?? "";
                    var value = row.GetValueOrDefault(valueKey)?.ToString() ?? "";
                    if (value.Length == 0) continue;
                    options.Add(new ParameterOption(label, value));
                }
            }
            catch (Exception ex)
            {
                return ApiResponse<List<ParameterOption>>.Fail(
                    $"加载选项失败：{ex.Message}", "OPTIONS_SQL_ERROR");
            }
        }
        else if (!string.IsNullOrWhiteSpace(def?.OptionsJson))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(def.OptionsJson!);
                if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        if (el.ValueKind == System.Text.Json.JsonValueKind.String)
                        {
                            var s = el.GetString() ?? "";
                            if (s.Length > 0) options.Add(new ParameterOption(s, s));
                        }
                        else if (el.ValueKind == System.Text.Json.JsonValueKind.Object)
                        {
                            var label = el.TryGetProperty("label", out var l) ? l.ToString() : "";
                            var value = el.TryGetProperty("value", out var v) ? v.ToString() : label;
                            options.Add(new ParameterOption(label, value));
                        }
                    }
                }
            }
            catch { /* 选项配置不合法时返回空列表 */ }
        }

        return ApiResponse<List<ParameterOption>>.Ok(options);
    }
}
