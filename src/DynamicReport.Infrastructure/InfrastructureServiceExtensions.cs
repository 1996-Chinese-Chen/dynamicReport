using DynamicReport.Application.Interfaces;
using DynamicReport.Infrastructure.Export;
using DynamicReport.Infrastructure.Persistence;
using DynamicReport.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace DynamicReport.Infrastructure;

/// <summary>
/// DI 注册扩展 —— Infrastructure 层所有基础设施在这里聚合注册
/// Api 层只需 services.AddInfrastructure(config) 即可
/// </summary>
public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // ========== JWT ==========
        var jwtOptions = configuration.GetSection("Jwt").Get<JwtOptions>()
            ?? new JwtOptions
            {
                Secret = "DynamicReport-Default-Secret-Key-32chars!!",
                Issuer = "DynamicReport",
                Audience = "DynamicReport",
                ExpireMinutes = 1440
            };

        services.Configure<JwtOptions>(opt =>
        {
            opt.Secret = jwtOptions.Secret;
            opt.Issuer = jwtOptions.Issuer;
            opt.Audience = jwtOptions.Audience;
            opt.ExpireMinutes = jwtOptions.ExpireMinutes;
        });
        services.AddSingleton<IJwtService, JwtService>();

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = "Smart";
                options.DefaultAuthenticateScheme = "Smart";
                options.DefaultChallengeScheme = "Smart";
            })
            // 同时支持 JWT（管理端）与 API Key（第三方调用）
            .AddPolicyScheme("Smart", "JWT or API Key", options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    if (!string.IsNullOrEmpty(context.Request.Headers["X-Api-Key"])) return "ApiKey";
                    var auth = context.Request.Headers.Authorization.ToString();
                    if (auth.StartsWith("ApiKey ", StringComparison.OrdinalIgnoreCase)) return "ApiKey";
                    // MCP 客户端通常只支持 Authorization: Bearer，密钥以 dr_ 开头时按 API Key 处理
                    if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) &&
                        Application.Security.ApiKeyGenerator.LooksLikeKey(auth["Bearer ".Length..].Trim()))
                        return "ApiKey";
                    return JwtBearerDefaults.AuthenticationScheme;
                };
            })
            .AddJwtBearer(options =>
            {
                var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Secret));
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidateAudience = true,
                    ValidateLifetime = true, ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtOptions.Issuer, ValidAudience = jwtOptions.Audience,
                    IssuerSigningKey = key, ClockSkew = TimeSpan.Zero
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var jwtService = context.HttpContext.RequestServices.GetRequiredService<IJwtService>();
                        var token = context.Request.Headers["Authorization"]
                            .ToString().Replace("Bearer ", "", StringComparison.Ordinal);
                        var userInfo = jwtService.ParseToken(token);
                        if (userInfo != null)
                        {
                            var ctx = context.HttpContext.RequestServices.GetRequiredService<CurrentContext>();
                            ctx.Id = userInfo.Id; ctx.Username = userInfo.Username;
                            ctx.Email = userInfo.Email; ctx.DisplayName = userInfo.DisplayName;
                            ctx.Role = (Domain.Enums.UserRole)userInfo.Role;
                            ctx.TenantId = userInfo.TenantId; ctx.TenantCode = userInfo.TenantCode;
                            ctx.TenantName = userInfo.TenantName;

                            // 平台超管本身不属于任何租户，可通过 X-Tenant-Id 请求头临时切到指定租户，
                            // 从而使用数据源 / 模板 / AI 配置 / MCP 等需要租户上下文的业务功能。
                            // 普通租户用户忽略该头，避免越权访问其他租户数据。
                            if (ctx.Role == Domain.Enums.UserRole.SuperAdmin &&
                                int.TryParse(context.Request.Headers["X-Tenant-Id"].ToString(), out var switchedTenant) &&
                                switchedTenant > 0)
                            {
                                ctx.TenantId = switchedTenant;
                                ctx.TenantCode = null;
                                ctx.TenantName = null;
                            }
                        }
                        return Task.CompletedTask;
                    }
                };
            })
            .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>("ApiKey", "API Key", _ => { });
        services.AddAuthorization(options =>
        {
            // MCP 端点只接受租户 API Key，不接受 JWT，避免仅解析不验签的令牌被用于调用工具
            options.AddPolicy("ApiKeyOnly", policy =>
            {
                policy.AddAuthenticationSchemes("ApiKey");
                policy.RequireAuthenticatedUser();
            });
        });

        // ========== 敏感配置加密（连接串 / AI Key） ==========
        services.AddSingleton<ISecretProtector, SecretProtector>();

        // ========== CurrentContext (Scoped) ==========
        services.AddScoped<CurrentContext>();
        services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentContext>());
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentContext>());
        services.AddScoped<ICurrentApiKey>(sp => sp.GetRequiredService<CurrentContext>());

        // ========== 导出文件签名下载 ==========
        services.AddSingleton<IDownloadTokenService, DownloadTokenService>();

        // ========== 进程内缓存（元数据等） ==========
        services.AddMemoryCache();
        services.AddSingleton<ICacheService, Caching.MemoryCacheService>();

        // ========== 计数 / 限流后端：Redis（多实例共享）或进程内存 ==========
        services.AddSingleton<ICounterStore>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var logger = sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Caching.RedisCounterStore>>();

            if (!config.GetValue<bool>("Redis:Enabled") || string.IsNullOrWhiteSpace(config["Redis:ConnectionString"]))
            {
                logger.LogInformation("计数/限流后端：进程内存（单实例）");
                return new Caching.MemoryCounterStore();
            }

            try
            {
                var options = StackExchange.Redis.ConfigurationOptions.Parse(config["Redis:ConnectionString"]!);
                options.AbortOnConnectFail = false;
                options.ConnectTimeout = 3000;
                var multiplexer = StackExchange.Redis.ConnectionMultiplexer.Connect(options);
                multiplexer.GetDatabase().Ping(); // 启动时探测一次，连不上就走降级
                logger.LogInformation("计数/限流后端：Redis {Endpoints}",
                    string.Join(',', multiplexer.GetEndPoints()));
                return new Caching.RedisCounterStore(
                    multiplexer, config["Redis:InstanceName"] ?? "dynreport:", logger);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Redis 连接失败，计数/限流降级为进程内存：{Message}", ex.Message);
                return new Caching.MemoryCounterStore();
            }
        });

        // ========== SqlSugar 系统库 DbContext ==========
        services.AddScoped<IReportDbContext, ReportDbContext>();

        // ========== 业务数据源动态工厂 ==========
        services.AddSingleton<IDatasourceFactory, DatasourceFactory>();

        // ========== 报表导出 ==========
        services.AddScoped<IReportExporter, ReportExporter>();

        return services;
    }
}
