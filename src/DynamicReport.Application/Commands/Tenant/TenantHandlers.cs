using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Tenant;

public record CreateTenantCommand(
    string Code, string Name, string? Description = null,
    string? ContactEmail = null, string? ContactPhone = null,
    int MaxUsers = 100, int MaxDatasources = 20,
    string AdminEmail = null!, string AdminPassword = null!)
    : IRequest<ApiResponse<CreateTenantResult>>;
public record CreateTenantResult(int TenantId, string TenantCode, int AdminUserId);

public record GetTenantListQuery(
    int PageIndex = 1, int PageSize = 20, string? Keyword = null)
    : IRequest<ApiResponse<PagedResponse<TenantListItem>>>;
public record TenantListItem(
    int Id, string Code, string Name, bool IsActive,
    int UserCount, int DataSourceCount, int TemplateCount, DateTime CreatedAt);

public record UpdateTenantCommand(
    int Id, string Name, string? Description = null,
    string? ContactEmail = null, string? ContactPhone = null,
    int MaxUsers = 100, int MaxDatasources = 20) : IRequest<ApiResponse>;

public record ToggleTenantCommand(int Id) : IRequest<ApiResponse>;

public class CreateTenantHandler(IReportDbContext db, ICurrentUser user)
    : IRequestHandler<CreateTenantCommand, ApiResponse<CreateTenantResult>>
{
    public async Task<ApiResponse<CreateTenantResult>> Handle(CreateTenantCommand cmd, CancellationToken ct)
    {
        if (user.Role != UserRole.SuperAdmin)
            return ApiResponse<CreateTenantResult>.Fail("仅平台超级管理员可创建租户", "FORBIDDEN");

        var code = cmd.Code.ToUpper();
        var exists = await db.Db.Queryable<Domain.Entities.Tenant>().AnyAsync(t => t.Code == code);
        if (exists)
            return ApiResponse<CreateTenantResult>.Fail("租户编码已存在", "DUPLICATE");

        var emailExists = await db.Db.Queryable<AppUser>().AnyAsync(u => u.Email == cmd.AdminEmail);
        if (emailExists)
            return ApiResponse<CreateTenantResult>.Fail("管理员邮箱已被使用", "DUPLICATE");

        var tenant = new Domain.Entities.Tenant
        {
            Code = code, Name = cmd.Name,
            Description = cmd.Description, ContactEmail = cmd.ContactEmail,
            ContactPhone = cmd.ContactPhone, MaxUsers = cmd.MaxUsers, MaxDatasources = cmd.MaxDatasources,
            IsActive = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        await db.InsertAsync(tenant);

        var admin = new AppUser
        {
            TenantId = tenant.Id, Username = cmd.Code.ToLower() + "_admin",
            Email = cmd.AdminEmail,
            PasswordHash = PasswordHasher.Hash(cmd.AdminPassword),
            DisplayName = $"{cmd.Name} 管理员", Role = UserRole.TenantAdmin,
            IsActive = true, CreatedAt = DateTime.UtcNow
        };
        await db.InsertAsync(admin);

        return ApiResponse<CreateTenantResult>.Ok(new CreateTenantResult(tenant.Id, tenant.Code, admin.Id));
    }
}

public class GetTenantListHandler(IReportDbContext db, ICurrentUser user)
    : IRequestHandler<GetTenantListQuery, ApiResponse<PagedResponse<TenantListItem>>>
{
    public async Task<ApiResponse<PagedResponse<TenantListItem>>> Handle(GetTenantListQuery q, CancellationToken ct)
    {
        if (user.Role != UserRole.SuperAdmin)
            return ApiResponse<PagedResponse<TenantListItem>>.Fail("仅超级管理员可查看", "FORBIDDEN");

        var total = await db.Db.Queryable<Domain.Entities.Tenant>()
            .WhereIF(!string.IsNullOrEmpty(q.Keyword), t => t.Name.Contains(q.Keyword!) || t.Code.Contains(q.Keyword!))
            .CountAsync();

        var list = await db.Db.Queryable<Domain.Entities.Tenant>()
            .WhereIF(!string.IsNullOrEmpty(q.Keyword), t => t.Name.Contains(q.Keyword!) || t.Code.Contains(q.Keyword!))
            .OrderByDescending(t => t.CreatedAt)
            .Skip((q.PageIndex - 1) * q.PageSize).Take(q.PageSize)
            .ToListAsync();

        var items = list.Select(t => new TenantListItem(
            t.Id, t.Code, t.Name, t.IsActive,
            db.Db.Queryable<AppUser>().Count(u => u.TenantId == t.Id),
            db.Db.Queryable<Domain.Entities.DataSource>().Count(ds => ds.TenantId == t.Id),
            db.Db.Queryable<ReportTemplate>().Count(tp => tp.TenantId == t.Id),
            t.CreatedAt)).ToList();

        return ApiResponse<PagedResponse<TenantListItem>>.Ok(
            new PagedResponse<TenantListItem>(items, total, q.PageIndex, q.PageSize,
                (int)Math.Ceiling((double)total / q.PageSize)), total);
    }
}

public class UpdateTenantHandler(IReportDbContext db, ICurrentUser user)
    : IRequestHandler<UpdateTenantCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(UpdateTenantCommand cmd, CancellationToken ct)
    {
        if (user.Role != UserRole.SuperAdmin) return ApiResponse.Fail("仅超级管理员", "FORBIDDEN");
        var tenant = await db.Db.Queryable<Domain.Entities.Tenant>().FirstAsync(t => t.Id == cmd.Id);
        if (tenant == null) return ApiResponse.Fail("租户不存在", "NOT_FOUND");

        tenant.Name = cmd.Name; tenant.Description = cmd.Description;
        tenant.ContactEmail = cmd.ContactEmail; tenant.ContactPhone = cmd.ContactPhone;
        tenant.MaxUsers = cmd.MaxUsers; tenant.MaxDatasources = cmd.MaxDatasources;
        tenant.UpdatedAt = DateTime.UtcNow;
        await db.UpdateAsync(tenant);
        return ApiResponse.Ok();
    }
}

public class ToggleTenantHandler(IReportDbContext db, ICurrentUser user)
    : IRequestHandler<ToggleTenantCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(ToggleTenantCommand cmd, CancellationToken ct)
    {
        if (user.Role != UserRole.SuperAdmin) return ApiResponse.Fail("仅超级管理员", "FORBIDDEN");
        var tenant = await db.Db.Queryable<Domain.Entities.Tenant>().FirstAsync(t => t.Id == cmd.Id);
        if (tenant == null) return ApiResponse.Fail("租户不存在", "NOT_FOUND");

        tenant.IsActive = !tenant.IsActive;
        tenant.UpdatedAt = DateTime.UtcNow;
        await db.UpdateAsync(tenant);
        return ApiResponse.Ok();
    }
}
