using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using DynamicReport.Application.Interfaces;
using DynamicReport.Application.Security;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DynamicReport.Infrastructure.Security;

public sealed class ApiKeyAuthenticationOptions : AuthenticationSchemeOptions { }

/// <summary>
/// X-Api-Key 鉴权：第三方用租户生成的密钥调用开放 API。
/// 校验通过后把租户、模板范围写入 CurrentContext，后续 handler 按普通租户用户处理。
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<ApiKeyAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IReportDbContext db,
    CurrentContext current)
    : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var raw = Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            var auth = Request.Headers.Authorization.ToString();
            if (auth.StartsWith("ApiKey ", StringComparison.OrdinalIgnoreCase))
                raw = auth["ApiKey ".Length..].Trim();
            // 兼容只支持 Bearer 的 MCP 客户端（密钥以 dr_ 开头时才是 API Key）
            else if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var bearer = auth["Bearer ".Length..].Trim();
                if (ApiKeyGenerator.LooksLikeKey(bearer)) raw = bearer;
            }
        }

        if (!ApiKeyGenerator.LooksLikeKey(raw)) return AuthenticateResult.NoResult();

        var hash = ApiKeyGenerator.Hash(raw.Trim());
        var key = await db.Db.Queryable<ApiKey>()
            .FirstAsync(k => k.KeyHash == hash && k.IsActive);

        if (key == null) return AuthenticateResult.Fail("API Key 无效或已禁用");
        if (key.ExpiresAt.HasValue && key.ExpiresAt.Value < DateTime.UtcNow)
            return AuthenticateResult.Fail("API Key 已过期");
        if (!IpAllowed(key.IpWhitelist, Context.Connection.RemoteIpAddress?.ToString()))
            return AuthenticateResult.Fail("来源 IP 不在该密钥的白名单内");

        var ids = ParseTemplateIds(key.TemplateIds);
        current.IsApiKey = true;
        current.ApiKeyId = key.Id;
        current.AllowedTemplateIds = ids;
        current.Id = key.CreatedBy ?? 0;
        current.Username = $"apikey:{key.KeyPrefix}";
        current.Email = "";
        current.DisplayName = key.Name;
        current.Role = UserRole.TenantAdmin;
        current.TenantId = key.TenantId;
        current.RateLimitPerMinute = key.RateLimitPerMinute > 0 ? key.RateLimitPerMinute : 60;
        current.DailyQuota = key.DailyQuota > 0 ? key.DailyQuota : 10000;
        current.IpWhitelist = key.IpWhitelist;

        var tenant = await db.Db.Queryable<Tenant>().FirstAsync(t => t.Id == key.TenantId);
        if (tenant != null)
        {
            current.TenantCode = tenant.Code;
            current.TenantName = tenant.Name;
        }

        // 最后使用时间：5 分钟内只写一次，避免每个请求都更新
        if (key.LastUsedAt == null || key.LastUsedAt < DateTime.UtcNow.AddMinutes(-5))
        {
            await db.Db.Ado.ExecuteCommandAsync(
                "update api_keys set last_used_at = @now where id = @id",
                new { now = DateTime.UtcNow, id = key.Id });
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, current.Id.ToString()),
            new(ClaimTypes.Name, current.Username),
            new(ClaimTypes.Role, current.Role.ToString()),
            new("tenant_id", key.TenantId.ToString()),
            new("api_key_id", key.Id.ToString()),
            new("template_ids", string.Join(',', ids))
        };
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    private static bool IpAllowed(string? whitelist, string? ip)
    {
        if (string.IsNullOrWhiteSpace(whitelist)) return true;
        if (string.IsNullOrWhiteSpace(ip)) return false;

        foreach (var raw in whitelist.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw == "*") return true;
            if (raw.EndsWith('*'))
            {
                if (ip.StartsWith(raw[..^1], StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (string.Equals(raw, ip, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static List<int> ParseTemplateIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<int>();
        try { return JsonSerializer.Deserialize<List<int>>(json) ?? new List<int>(); }
        catch { return new List<int>(); }
    }
}
