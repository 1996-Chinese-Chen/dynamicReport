using DynamicReport.Application;
using DynamicReport.Application.Pipeline;
using DynamicReport.Infrastructure;
using DynamicReport.Api.Mcp;
using DynamicReport.Api.Middleware;
using FluentValidation;
using ModelContextProtocol.Server;
using Serilog;

// ========== 0. 创建 Builder ==========
var builder = WebApplication.CreateBuilder(args);

// ========== 1. Serilog（Host 级别） ==========
builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}{NewLine}{Message:lj}{NewLine}{Exception}")
    .WriteTo.File(
        "logs/log-.txt",
        rollingInterval: RollingInterval.Day,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level:u3}] {SourceContext}{Message:lj}{NewLine}{Exception}"));

// ========== 2. 基础服务 ==========
builder.Services.AddOpenApi("v1");
builder.Services.AddMemoryCache();

// CORS：配置 Cors:AllowedOrigins 白名单；未配置或含 "*" 时保持兼容（允许任意来源）
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        if (allowedOrigins.Length == 0 || allowedOrigins.Contains("*"))
            policy.AllowAnyOrigin();
        else
            policy.WithOrigins(allowedOrigins);
        policy.AllowAnyMethod().AllowAnyHeader();
    });
});

// 限流计数走 ICounterStore：未配置 Redis 时用进程内存，配置后多实例共享

// ========== 3. Infrastructure（JWT / CurrentContext / DbContext / 数据源工厂 / 导出器） ==========
builder.Services.AddInfrastructure(builder.Configuration);

// 登录安全策略（Security 配置段，未配置时使用默认值：5 次失败锁 5 分钟）
builder.Services.AddSingleton(new DynamicReport.Application.Options.LoginSecurityOptions
{
    MaxFailures = builder.Configuration.GetValue("Security:LoginMaxFailures", 5),
    LockMinutes = builder.Configuration.GetValue("Security:LoginLockMinutes", 5)
});

// ========== 4. FluentValidation 校验器（自动扫描 Application 程序集） ==========
builder.Services.AddValidatorsFromAssembly(typeof(ApplicationMarker).Assembly);

// ========== 5. MediatR + Pipeline Behaviors ==========
builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(ApplicationMarker).Assembly);

    // 注册顺序 = 执行顺序（由内到外）
    cfg.AddOpenBehavior(typeof(TenantBehavior<,>));
    cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
    cfg.AddOpenBehavior(typeof(PerformanceBehavior<,>));
    cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
    cfg.AddOpenBehavior(typeof(ExceptionBehavior<,>));
});

// ========== 6. Controllers ==========
builder.Services.AddControllers()
    .AddApplicationPart(typeof(ApplicationMarker).Assembly);

// ========== 7. 报表执行内核（缓存 / 分页 / 超时 / 导出共用） ==========
builder.Services.AddScoped<
    DynamicReport.Application.Commands.Report.IReportRunner,
    DynamicReport.Application.Commands.Report.ReportRunner>();

// ========== 7. MCP Server（官方 ModelContextProtocol SDK） ==========
builder.Services.AddHttpContextAccessor();
builder.Services.AddHostedService<DynamicReport.Api.Services.ExportCleanupService>();
builder.Services.AddHostedService<DynamicReport.Api.Services.ReportSchedulerService>();
builder.Services.AddHttpClient();
builder.Services.AddScoped<DynamicReport.Application.Interfaces.IScheduleRunner,
    DynamicReport.Api.Services.ScheduleRunner>();
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithTools<ReportTools>();

// ========== 构建 ==========
var app = builder.Build();

// 命令行工具：敏感配置加密迁移 / 主密钥轮换（执行完立即退出，不启动 Web 服务）
if (args.Any(a => a.Equals("--migrate-secrets", StringComparison.OrdinalIgnoreCase)))
{
    Environment.Exit(await DynamicReport.Api.Services.SecretMigrationTool.RunAsync(app.Services, args));
}

// 启动日志：确认当前限流/计数后端
app.Logger.LogInformation("限流/计数后端：{Backend}",
    app.Services.GetRequiredService<DynamicReport.Application.Interfaces.ICounterStore>().BackendName);

// 启动安全检查：JWT 仍使用默认/过短密钥时告警（生产应由环境变量 Jwt__Secret 覆盖）
var jwtSecret = app.Configuration["Jwt:Secret"];
if (string.IsNullOrWhiteSpace(jwtSecret) ||
    jwtSecret.Contains("32chars", StringComparison.OrdinalIgnoreCase) ||
    jwtSecret.Length < 32)
{
    app.Logger.LogWarning("检测到 Jwt:Secret 使用默认值或长度不足 32 位，生产环境请通过环境变量 Jwt__Secret 覆盖");
}

// 下载链接签名密钥：两个配置都为空时直接启动失败，避免回退到源码常量
if (string.IsNullOrWhiteSpace(app.Configuration["ApiKey:DownloadSecret"]) &&
    string.IsNullOrWhiteSpace(app.Configuration["Jwt:Secret"]))
{
    throw new InvalidOperationException("必须配置 ApiKey:DownloadSecret 或 Jwt:Secret，用于导出文件下载链接签名");
}

// 启动时确保 API Key 表存在（幂等，数据库未就绪时不影响启动）
try
{
    using var initScope = app.Services.CreateScope();
    var reportDb = initScope.ServiceProvider
        .GetRequiredService<DynamicReport.Application.Interfaces.IReportDbContext>();
    reportDb.Db.Ado.ExecuteCommand("""
        CREATE TABLE IF NOT EXISTS api_keys (
            id SERIAL PRIMARY KEY,
            tenant_id INTEGER NOT NULL,
            name VARCHAR(100) NOT NULL,
            key_prefix VARCHAR(24) NOT NULL,
            key_hash VARCHAR(64) NOT NULL UNIQUE,
            template_ids TEXT,
            is_active BOOLEAN NOT NULL DEFAULT TRUE,
            expires_at TIMESTAMP,
            last_used_at TIMESTAMP,
            created_by INTEGER,
            created_at TIMESTAMP NOT NULL DEFAULT NOW(),
            updated_at TIMESTAMP NOT NULL DEFAULT NOW()
        );
        CREATE INDEX IF NOT EXISTS idx_api_keys_tenant ON api_keys(tenant_id);

        -- 限流与 IP 白名单（老库自动补齐）
        ALTER TABLE api_keys ADD COLUMN IF NOT EXISTS rate_limit_per_minute INTEGER NOT NULL DEFAULT 60;
        ALTER TABLE api_keys ADD COLUMN IF NOT EXISTS daily_quota INTEGER NOT NULL DEFAULT 10000;
        ALTER TABLE api_keys ADD COLUMN IF NOT EXISTS ip_whitelist TEXT;

        -- API Key 调用用量明细（用于统计与每日配额）
        CREATE TABLE IF NOT EXISTS api_key_usages (
            id BIGSERIAL PRIMARY KEY,
            api_key_id INTEGER NOT NULL,
            tenant_id INTEGER NOT NULL,
            template_id INTEGER,
            method VARCHAR(10) NOT NULL,
            path VARCHAR(200) NOT NULL,
            status_code INTEGER NOT NULL,
            duration_ms INTEGER NOT NULL,
            created_at TIMESTAMP NOT NULL DEFAULT NOW()
        );
        CREATE INDEX IF NOT EXISTS idx_api_key_usages_key_time ON api_key_usages(api_key_id, created_at);

        -- 定时报表任务
        CREATE TABLE IF NOT EXISTS report_schedules (
            id SERIAL PRIMARY KEY,
            tenant_id INTEGER NOT NULL,
            template_id INTEGER NOT NULL,
            name VARCHAR(100) NOT NULL,
            cron VARCHAR(100) NOT NULL,
            time_zone VARCHAR(60) NOT NULL DEFAULT 'Asia/Shanghai',
            format VARCHAR(10) NOT NULL DEFAULT 'xlsx',
            parameters_json TEXT,
            channels_json TEXT,
            is_active BOOLEAN NOT NULL DEFAULT TRUE,
            last_run_at TIMESTAMP,
            next_run_at TIMESTAMP,
            last_status VARCHAR(20),
            last_error TEXT,
            created_by INTEGER,
            created_at TIMESTAMP NOT NULL DEFAULT NOW(),
            updated_at TIMESTAMP NOT NULL DEFAULT NOW()
        );
        CREATE INDEX IF NOT EXISTS idx_report_schedules_due ON report_schedules(is_active, next_run_at);
        CREATE INDEX IF NOT EXISTS idx_report_schedules_tenant ON report_schedules(tenant_id);

        -- 报表执行保护与缓存（老库自动补齐）
        ALTER TABLE report_templates ADD COLUMN IF NOT EXISTS timeout_seconds INTEGER NOT NULL DEFAULT 120;
        ALTER TABLE report_templates ADD COLUMN IF NOT EXISTS max_rows INTEGER NOT NULL DEFAULT 100000;
        ALTER TABLE report_templates ADD COLUMN IF NOT EXISTS cache_seconds INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE report_templates ADD COLUMN IF NOT EXISTS cache_version INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE report_templates ADD COLUMN IF NOT EXISTS paging_mode VARCHAR(20) NOT NULL DEFAULT 'Client';
        ALTER TABLE report_templates ADD COLUMN IF NOT EXISTS is_public BOOLEAN NOT NULL DEFAULT TRUE;

        -- 参数表单化（显示名 / 控件 / 选项）
        ALTER TABLE template_parameters ADD COLUMN IF NOT EXISTS display_name VARCHAR(100);
        ALTER TABLE template_parameters ADD COLUMN IF NOT EXISTS control_type VARCHAR(30) NOT NULL DEFAULT 'input';
        ALTER TABLE template_parameters ADD COLUMN IF NOT EXISTS options_json TEXT;
        ALTER TABLE template_parameters ADD COLUMN IF NOT EXISTS options_sql TEXT;

        -- 报表授权（模板设为私有后按成员授权）
        CREATE TABLE IF NOT EXISTS report_template_permissions (
            id SERIAL PRIMARY KEY,
            tenant_id INTEGER NOT NULL,
            template_id INTEGER NOT NULL,
            user_id INTEGER NOT NULL,
            can_run BOOLEAN NOT NULL DEFAULT TRUE,
            can_export BOOLEAN NOT NULL DEFAULT TRUE,
            created_at TIMESTAMP NOT NULL DEFAULT NOW(),
            UNIQUE (template_id, user_id)
        );
        CREATE INDEX IF NOT EXISTS idx_rtp_user ON report_template_permissions(tenant_id, user_id);

        -- 报表收藏
        CREATE TABLE IF NOT EXISTS report_favorites (
            id SERIAL PRIMARY KEY,
            tenant_id INTEGER NOT NULL,
            user_id INTEGER NOT NULL,
            template_id INTEGER NOT NULL,
            created_at TIMESTAMP NOT NULL DEFAULT NOW(),
            UNIQUE (user_id, template_id)
        );

        -- 分享链接（带参数 / 有效期 / 密码 / 次数）
        CREATE TABLE IF NOT EXISTS report_shares (
            id SERIAL PRIMARY KEY,
            tenant_id INTEGER NOT NULL,
            template_id INTEGER NOT NULL,
            token VARCHAR(64) NOT NULL UNIQUE,
            name VARCHAR(120),
            parameters_json TEXT,
            password_hash VARCHAR(128),
            expires_at TIMESTAMP,
            max_views INTEGER NOT NULL DEFAULT 0,
            view_count INTEGER NOT NULL DEFAULT 0,
            allow_export BOOLEAN NOT NULL DEFAULT TRUE,
            is_active BOOLEAN NOT NULL DEFAULT TRUE,
            created_by INTEGER,
            created_at TIMESTAMP NOT NULL DEFAULT NOW()
        );
        CREATE INDEX IF NOT EXISTS idx_report_shares_token ON report_shares(token);

        -- 模板版本快照
        CREATE TABLE IF NOT EXISTS template_versions (
            id SERIAL PRIMARY KEY,
            tenant_id INTEGER NOT NULL,
            template_id INTEGER NOT NULL,
            version INTEGER NOT NULL,
            snapshot TEXT NOT NULL,
            change_summary VARCHAR(200),
            created_by INTEGER,
            created_at TIMESTAMP NOT NULL DEFAULT NOW()
        );
        CREATE INDEX IF NOT EXISTS idx_template_versions ON template_versions(template_id, version DESC);
        """);
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "初始化 api_keys 表失败（数据库可能未就绪），首次使用密钥前请手动执行 init-db/06-api-keys.sql");
}

// 历史导出文件曾在 wwwroot/exports 下（可被静态地址直接访问），启动时清理掉
try
{
    var legacyExportDir = Path.Combine(
        app.Environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"), "exports");
    if (Directory.Exists(legacyExportDir)) Directory.Delete(legacyExportDir, true);
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "清理旧导出目录失败");
}

Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "exports"));

// ========== 8. 中间件管道 ==========

// 全局异常 → 统一 ApiResponse
app.UseMiddleware<GlobalExceptionMiddleware>();

app.UseSerilogRequestLogging();

// 安全响应头（常开）
app.Use(async (ctx, next) =>
{
    var headers = ctx.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "SAMEORIGIN";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

// HTTPS 强制（默认关闭，避免破坏本地 HTTP 调试；生产置 Security__RequireHttps=true）
if (app.Configuration.GetValue<bool>("Security:RequireHttps"))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// 静态文件：前端 SPA 静态资源（Docker 镜像内拷贝到 wwwroot）
app.UseStaticFiles();

app.UseCors("AllowAll");
app.UseRouting();
// 登录 / 分享 / MCP 限流（计数后端由 ICounterStore 决定：内存或 Redis）
app.UseMiddleware<RateLimitMiddleware>();
app.UseAuthentication();
// API Key 限流 + 用量统计（放在认证之后，才能拿到密钥上下文）
app.UseMiddleware<ApiKeyUsageMiddleware>();
app.UseAuthorization();

// ========== 9. 路由 ==========
app.MapControllers();
app.MapOpenApi();
app.MapMcp("/mcp") // 内置 MCP Server（Streamable HTTP），仅接受租户 API Key，不接受 JWT
    .RequireAuthorization("ApiKeyOnly")
    .RequireRateLimiting("mcp");

app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Time = DateTime.UtcNow }));

// ========== 10. 前端静态资源（Docker 镜像内会把 web/dist 拷到 wwwroot） ==========
var spaIndex = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot"), "index.html");
if (File.Exists(spaIndex))
{
    app.MapGet("/", () => Results.File(spaIndex, "text/html; charset=utf-8"));
}
else
{
    app.MapGet("/", () => Results.Ok(new
    {
        Name = "Dynamic Report System API",
        Version = "1.0.0",
        Status = "Running",
        Time = DateTime.UtcNow,
        Endpoints = new
        {
            Health = "/health",
            OpenApi = "/openapi/v1.json",
            Mcp = "/mcp",
            Api = "/api"
        }
    }));
}

app.Run();
