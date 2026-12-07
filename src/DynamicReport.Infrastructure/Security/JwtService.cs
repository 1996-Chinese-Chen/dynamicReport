using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DynamicReport.Application.Interfaces;
using Microsoft.IdentityModel.Tokens;

namespace DynamicReport.Infrastructure.Security;

/// <summary>
/// JWT 服务实现
/// </summary>
public class JwtService : IJwtService
{
    private readonly JwtOptions _options;

    static JwtService()
    {
        // 关键：关闭默认 claim 类型映射，否则 "sub" 会被改写成
        // http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier
        JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
        JwtSecurityTokenHandler.DefaultOutboundClaimTypeMap.Clear();
    }

    public JwtService(Microsoft.Extensions.Options.IOptions<JwtOptions> options)
    {
        _options = options.Value;
    }

    public string GenerateToken(JwtUserInfo user)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new("username", user.Username),
            new("role", user.Role.ToString()),
            new("tenant_id", user.TenantId?.ToString() ?? ""),
            new("tenant_code", user.TenantCode ?? ""),
            new("tenant_name", user.TenantName ?? "")
        };

        if (!string.IsNullOrEmpty(user.DisplayName))
            claims.Add(new("display_name", user.DisplayName));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_options.ExpireMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public JwtUserInfo? ParseToken(string token)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var jwt = handler.ReadJwtToken(token);

            var claim = (string key) => jwt.Claims.FirstOrDefault(c => c.Type == key)?.Value;

            return new JwtUserInfo(
                Id: int.Parse(claim(JwtRegisteredClaimNames.Sub) ?? "0"),
                Username: claim("username") ?? "",
                Email: claim(JwtRegisteredClaimNames.Email) ?? "",
                DisplayName: claim("display_name"),
                Role: int.TryParse(claim("role"), out var r) ? r : 0,
                TenantId: int.TryParse(claim("tenant_id"), out var t) && t > 0 ? t : null,
                TenantCode: claim("tenant_code"),
                TenantName: claim("tenant_name"));
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>JWT 配置</summary>
public class JwtOptions
{
    public string Secret { get; set; } = "";
    public string Issuer { get; set; } = "DynamicReport";
    public string Audience { get; set; } = "DynamicReport";
    public int ExpireMinutes { get; set; } = 1440; // 24h
}
