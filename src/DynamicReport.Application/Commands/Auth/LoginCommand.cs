using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Application.Options;
using DynamicReport.Domain.Entities;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Auth;

public record LoginCommand(string Email, string Password) : IRequest<ApiResponse<LoginResult>>;
public record LoginResult(string Token, DateTime ExpiresAt, UserInfo User);
public record UserInfo(
    int Id, string Username, string Email, string? DisplayName,
    int Role, int? TenantId, string? TenantCode, string? TenantName);

public class LoginHandler(
    IReportDbContext db, IJwtService jwtService, ICounterStore counters, LoginSecurityOptions security)
    : IRequestHandler<LoginCommand, ApiResponse<LoginResult>>
{
    // 账号不存在时也跑一次哈希校验，避免通过响应时间差异枚举账号
    private static readonly string DummyHash = PasswordHasher.Hash(Guid.NewGuid().ToString("N"));

    public async Task<ApiResponse<LoginResult>> Handle(LoginCommand cmd, CancellationToken ct)
    {
        var maxFailures = security.MaxFailures > 0 ? security.MaxFailures : 5;
        var lockMinutes = security.LockMinutes > 0 ? security.LockMinutes : 5;
        var failureWindow = TimeSpan.FromMinutes(lockMinutes);

        var email = (cmd.Email ?? "").Trim();
        var failKey = $"login:fail:{email.ToLowerInvariant()}";
        var lockKey = $"login:lock:{email.ToLowerInvariant()}";

        if (await counters.GetAsync(lockKey) > 0)
            return ApiResponse<LoginResult>.Fail($"登录失败次数过多，请 {lockMinutes} 分钟后再试", "LOGIN_LOCKED");

        var user = await db.Db.Queryable<AppUser>().FirstAsync(u => u.Email == email);
        var passwordOk = PasswordHasher.Verify(cmd.Password, user?.PasswordHash ?? DummyHash);

        if (user == null || !user.IsActive || !passwordOk)
        {
            var failures = await counters.IncrementAsync(failKey, failureWindow);
            if (failures >= maxFailures)
            {
                await counters.SetAsync(lockKey, 1, failureWindow);
                await counters.RemoveAsync(failKey);
            }
            // 账号不存在 / 已停用 / 密码错误统一文案，避免枚举
            return ApiResponse<LoginResult>.Fail("用户名或密码错误", "INVALID_CREDENTIALS");
        }

        await counters.RemoveAsync(failKey);
        await counters.RemoveAsync(lockKey);
        string? tenantCode = null, tenantName = null;
        if (user.TenantId.HasValue)
        {
            var tenant = await db.Db.Queryable<Domain.Entities.Tenant>().FirstAsync(t => t.Id == user.TenantId);
            if (tenant != null && !tenant.IsActive)
                return ApiResponse<LoginResult>.Fail("租户已停用", "TENANT_INACTIVE");
            tenantCode = tenant?.Code; tenantName = tenant?.Name;
        }

        var expiresAt = DateTime.UtcNow.AddHours(24);
        var jwtUser = new JwtUserInfo(
            Id: user.Id, Username: user.Username, Email: user.Email,
            DisplayName: user.DisplayName, Role: (int)user.Role,
            TenantId: user.TenantId, TenantCode: tenantCode, TenantName: tenantName);

        var token = jwtService.GenerateToken(jwtUser);
        user.LastLoginAt = DateTime.UtcNow;
        await db.UpdateAsync(user);

        return ApiResponse<LoginResult>.Ok(new LoginResult(
            Token: token, ExpiresAt: expiresAt,
            User: new UserInfo(
                user.Id, user.Username, user.Email, user.DisplayName,
                (int)user.Role, user.TenantId, tenantCode, tenantName)));
    }
}
