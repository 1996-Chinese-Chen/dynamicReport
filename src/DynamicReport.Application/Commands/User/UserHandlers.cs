using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.User;

public record UserListItem(
    int Id, string Username, string Email, string? DisplayName,
    string Role, bool IsActive, DateTime? LastLoginAt, DateTime CreatedAt,
    int? TenantId = null, string? TenantName = null);

public record UserDetail(
    int Id, string Username, string Email, string? DisplayName, string Role, bool IsActive);

public record GetUserListQuery : IRequest<ApiResponse<List<UserListItem>>>;

public record SaveUserCommand(
    int? Id, string Username, string Email, string? Password,
    string? DisplayName, string Role = "User", bool IsActive = true,
    int? TenantId = null)
    : IRequest<ApiResponse<int>>;

public record DeleteUserCommand(int Id) : IRequest<ApiResponse>;

public record ResetPasswordCommand(int UserId, string NewPassword) : IRequest<ApiResponse>;

public record GetMeQuery : IRequest<ApiResponse<UserDetail>>;

/// <summary>当前登录用户信息 + 权限</summary>
public class GetMeHandler(IReportDbContext db, ICurrentUser me)
    : IRequestHandler<GetMeQuery, ApiResponse<UserDetail>>
{
    public async Task<ApiResponse<UserDetail>> Handle(GetMeQuery q, CancellationToken ct)
    {
        if (me.Id <= 0) return ApiResponse<UserDetail>.Fail("未登录", "UNAUTHORIZED");
        var u = await db.Db.Queryable<AppUser>().FirstAsync(x => x.Id == me.Id);
        if (u == null) return ApiResponse<UserDetail>.Fail("用户不存在", "NOT_FOUND");

        return ApiResponse<UserDetail>.Ok(new UserDetail(
            u.Id, u.Username, u.Email, u.DisplayName, u.Role.ToString(), u.IsActive));
    }
}

public class GetUserListHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser me)
    : IRequestHandler<GetUserListQuery, ApiResponse<List<UserListItem>>>
{
    public async Task<ApiResponse<List<UserListItem>>> Handle(GetUserListQuery q, CancellationToken ct)
    {
        if (me.Role is not (UserRole.TenantAdmin or UserRole.SuperAdmin))
            return ApiResponse<List<UserListItem>>.Fail("无权查看用户列表", "FORBIDDEN");

        var query = db.Db.Queryable<AppUser>();
        query = me.Role == UserRole.SuperAdmin
            ? query.Where(u => tenant.TenantId == null || u.TenantId == tenant.TenantId)
            : query.Where(u => u.TenantId == tenant.TenantId);

        var list = await query.OrderBy(u => u.Id).ToListAsync();

        // 超管需要看到每个成员归属哪个租户
        var tenantMap = new Dictionary<int, string>();
        if (me.Role == UserRole.SuperAdmin)
        {
            var tenants = await db.Db.Queryable<Domain.Entities.Tenant>().ToListAsync();
            tenantMap = tenants.ToDictionary(t => t.Id, t => t.Name);
        }

        return ApiResponse<List<UserListItem>>.Ok(list.Select(u => new UserListItem(
            u.Id, u.Username, u.Email, u.DisplayName, u.Role.ToString(),
            u.IsActive, u.LastLoginAt, u.CreatedAt,
            u.TenantId,
            u.TenantId.HasValue && tenantMap.TryGetValue(u.TenantId.Value, out var tn) ? tn : null)).ToList());
    }
}

public class SaveUserHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser me)
    : IRequestHandler<SaveUserCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(SaveUserCommand cmd, CancellationToken ct)
    {
        if (me.Role is not (UserRole.TenantAdmin or UserRole.SuperAdmin))
            return ApiResponse<int>.Fail("无权限", "FORBIDDEN");

        if (string.IsNullOrWhiteSpace(cmd.Username)) return ApiResponse<int>.Fail("用户名不能为空", "VALIDATION");
        if (string.IsNullOrWhiteSpace(cmd.Email)) return ApiResponse<int>.Fail("邮箱不能为空", "VALIDATION");
        if (!Enum.TryParse<UserRole>(cmd.Role, true, out var role))
            return ApiResponse<int>.Fail("角色不合法", "VALIDATION");

        // 只有 SuperAdmin 能创建 SuperAdmin / 跨租户
        if (role == UserRole.SuperAdmin && me.Role != UserRole.SuperAdmin)
            return ApiResponse<int>.Fail("仅平台管理员可创建超级管理员", "FORBIDDEN");

        // 租户归属：超管可为成员指定租户（默认落在右上角当前租户），租户管理员只能落在自己租户
        int? targetTenantId;
        if (role == UserRole.SuperAdmin)
        {
            targetTenantId = null;
        }
        else if (me.Role == UserRole.SuperAdmin)
        {
            targetTenantId = cmd.TenantId ?? tenant.TenantId;
            if (targetTenantId == null)
                return ApiResponse<int>.Fail("请先选择该成员所属的租户", "VALIDATION");
            var tenantExists = await db.Db.Queryable<Domain.Entities.Tenant>()
                .AnyAsync(t => t.Id == targetTenantId.Value);
            if (!tenantExists) return ApiResponse<int>.Fail("所属租户不存在", "NOT_FOUND");
        }
        else
        {
            targetTenantId = tenant.TenantId;
            if (targetTenantId == null)
                return ApiResponse<int>.Fail("需要租户上下文", "NO_TENANT");
        }

        AppUser entity;
        if (cmd.Id is > 0)
        {
            entity = await db.Db.Queryable<AppUser>().FirstAsync(u => u.Id == cmd.Id.Value);
            if (entity == null) return ApiResponse<int>.Fail("用户不存在", "NOT_FOUND");

            if (me.Role != UserRole.SuperAdmin && entity.TenantId != tenant.TenantId)
                return ApiResponse<int>.Fail("无权修改其他租户用户", "FORBIDDEN");

            entity.Username = cmd.Username.Trim();
            entity.Email = cmd.Email.Trim();
            entity.DisplayName = cmd.DisplayName;
            entity.Role = role;
            entity.TenantId = targetTenantId;
            entity.IsActive = cmd.IsActive;
            entity.UpdatedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(cmd.Password))
                entity.PasswordHash = PasswordHasher.Hash(cmd.Password);

            await db.UpdateAsync(entity);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(cmd.Password) || cmd.Password.Length < 6)
                return ApiResponse<int>.Fail("初始密码至少 6 位", "VALIDATION");

            var dup = await db.Db.Queryable<AppUser>().AnyAsync(u => u.Email == cmd.Email);
            if (dup) return ApiResponse<int>.Fail("邮箱已存在", "DUPLICATE");

            entity = new AppUser
            {
                TenantId = targetTenantId,
                Username = cmd.Username.Trim(),
                Email = cmd.Email.Trim(),
                PasswordHash = PasswordHasher.Hash(cmd.Password),
                DisplayName = cmd.DisplayName,
                Role = role,
                IsActive = cmd.IsActive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            await db.InsertAsync(entity);
        }

        return ApiResponse<int>.Ok(entity.Id);
    }
}

public class DeleteUserHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser me)
    : IRequestHandler<DeleteUserCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(DeleteUserCommand cmd, CancellationToken ct)
    {
        if (me.Role is not (UserRole.TenantAdmin or UserRole.SuperAdmin))
            return ApiResponse.Fail("无权限", "FORBIDDEN");
        if (cmd.Id == me.Id) return ApiResponse.Fail("不能删除自己", "VALIDATION");

        var u = await db.Db.Queryable<AppUser>().FirstAsync(x => x.Id == cmd.Id);
        if (u == null) return ApiResponse.Fail("用户不存在", "NOT_FOUND");
        if (me.Role != UserRole.SuperAdmin && u.TenantId != tenant.TenantId)
            return ApiResponse.Fail("无权删除其他租户用户", "FORBIDDEN");

        // 该用户可能创建过数据源/模板、执行过报表，先把外键引用置空再删除
        await db.Db.Ado.ExecuteCommandAsync(
            "update report_execution_logs set executed_by = null where executed_by = @id", new { id = cmd.Id });
        await db.Db.Ado.ExecuteCommandAsync(
            "update data_sources set created_by = null where created_by = @id", new { id = cmd.Id });
        await db.Db.Ado.ExecuteCommandAsync(
            "update report_templates set created_by = null where created_by = @id", new { id = cmd.Id });

        await db.DeleteAsync<AppUser>(cmd.Id);
        return ApiResponse.Ok();
    }
}

public class ResetPasswordHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser me)
    : IRequestHandler<ResetPasswordCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(ResetPasswordCommand cmd, CancellationToken ct)
    {
        if (me.Role is not (UserRole.TenantAdmin or UserRole.SuperAdmin))
            return ApiResponse.Fail("无权限", "FORBIDDEN");
        if (string.IsNullOrWhiteSpace(cmd.NewPassword) || cmd.NewPassword.Length < 6)
            return ApiResponse.Fail("密码至少 6 位", "VALIDATION");

        var u = await db.Db.Queryable<AppUser>().FirstAsync(x => x.Id == cmd.UserId);
        if (u == null) return ApiResponse.Fail("用户不存在", "NOT_FOUND");
        if (me.Role != UserRole.SuperAdmin && u.TenantId != tenant.TenantId)
            return ApiResponse.Fail("无权操作", "FORBIDDEN");

        u.PasswordHash = PasswordHasher.Hash(cmd.NewPassword);
        u.UpdatedAt = DateTime.UtcNow;
        await db.UpdateAsync(u);
        return ApiResponse.Ok();
    }
}
