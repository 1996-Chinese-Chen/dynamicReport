using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Report;

public record CreateShareCommand(
    int TemplateId,
    Dictionary<string, object?>? Parameters = null,
    int ExpiresHours = 168,
    string? Password = null,
    int MaxViews = 0,
    bool AllowExport = true,
    string? Name = null)
    : IRequest<ApiResponse<ShareCreatedResult>>;

public record ShareCreatedResult(int Id, string Token, DateTime? ExpiresAt, string Path);

public record ShareListItem(
    int Id, int TemplateId, string TemplateName, string Token, string? Name,
    DateTime? ExpiresAt, int MaxViews, int ViewCount, bool AllowExport,
    bool HasPassword, bool IsActive, DateTime CreatedAt);

public record GetShareListQuery(int? TemplateId = null)
    : IRequest<ApiResponse<List<ShareListItem>>>;

public record RevokeShareCommand(int Id) : IRequest<ApiResponse>;

public record ResolveShareQuery(string Token, string? Password = null)
    : IRequest<ApiResponse<ShareInfo>>;

public record ShareInfo(
    int TemplateId, string TemplateName, string TemplateCode, string? Description,
    bool AllowExport, DateTime? ExpiresAt, int ViewCount, int MaxViews,
    bool RequiresPassword, string? ChartConfig, string? SheetConfigs = null);

public record RunShareQuery(
    string Token, string? Password = null, string OutputFormat = "Json",
    int PageSize = 0, int PageIndex = 1)
    : IRequest<ApiResponse<ReportRunResult>>;

public class CreateShareHandler(
    IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<CreateShareCommand, ApiResponse<ShareCreatedResult>>
{
    public async Task<ApiResponse<ShareCreatedResult>> Handle(CreateShareCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null)
            return ApiResponse<ShareCreatedResult>.Fail("请先选择租户", "TENANT_REQUIRED");

        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == cmd.TemplateId && t.TenantId == tenant.TenantId && t.IsActive);
        if (tpl == null) return ApiResponse<ShareCreatedResult>.Fail("模板不存在", "NOT_FOUND");

        var privileged = user.Role is UserRole.SuperAdmin or UserRole.TenantAdmin;
        if (!privileged && !tpl.IsPublic)
        {
            var perm = await db.Db.Queryable<ReportTemplatePermission>()
                .FirstAsync(p => p.TemplateId == tpl.Id && p.UserId == user.Id);
            if (perm == null || !perm.CanExport)
                return ApiResponse<ShareCreatedResult>.Fail("你没有分享该报表的权限", "FORBIDDEN");
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var expires = cmd.ExpiresHours > 0
            ? DateTime.UtcNow.AddHours(Math.Clamp(cmd.ExpiresHours, 1, 24 * 365))
            : (DateTime?)null;

        var share = new ReportShare
        {
            TenantId = tenant.TenantId.Value,
            TemplateId = cmd.TemplateId,
            Token = token,
            Name = string.IsNullOrWhiteSpace(cmd.Name) ? tpl.Name : cmd.Name,
            ParametersJson = JsonSerializer.Serialize(cmd.Parameters ?? new Dictionary<string, object?>()),
            PasswordHash = string.IsNullOrWhiteSpace(cmd.Password) ? null : HashPassword(token, cmd.Password),
            ExpiresAt = expires,
            MaxViews = Math.Max(0, cmd.MaxViews),
            AllowExport = cmd.AllowExport,
            IsActive = true,
            CreatedBy = user.Id,
            CreatedAt = DateTime.UtcNow
        };
        await db.InsertAsync(share);

        return ApiResponse<ShareCreatedResult>.Ok(new ShareCreatedResult(
            share.Id, token, expires, $"/share/{token}"));
    }

    private const int Pbkdf2Iterations = 100_000;
    private const string Pbkdf2Prefix = "pbkdf2$";
    private const int SaltSize = 16;
    private const int HashSize = 32;

    internal static string HashPassword(string token, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(token + ":" + password), salt,
            Pbkdf2Iterations, HashAlgorithmName.SHA256, HashSize);
        return $"{Pbkdf2Prefix}{Pbkdf2Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    internal static bool VerifyPassword(string token, string? password, string? hash)
    {
        if (string.IsNullOrEmpty(hash)) return true;
        if (string.IsNullOrEmpty(password)) return false;

        if (hash.StartsWith(Pbkdf2Prefix, StringComparison.Ordinal))
        {
            try
            {
                var parts = hash.Split('$');
                if (parts.Length != 4 || !int.TryParse(parts[1], out var iterations)) return false;
                var salt = Convert.FromBase64String(parts[2]);
                var expected = Convert.FromBase64String(parts[3]);
                var actual = Rfc2898DeriveBytes.Pbkdf2(
                    Encoding.UTF8.GetBytes(token + ":" + password), salt,
                    iterations, HashAlgorithmName.SHA256, expected.Length);
                return CryptographicOperations.FixedTimeEquals(expected, actual);
            }
            catch
            {
                return false;
            }
        }

        // 兼容历史 SHA256(token:password) 哈希
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(HashLegacy(token, password)),
            Encoding.UTF8.GetBytes(hash));
    }

    private static string HashLegacy(string token, string password)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token + ":" + password)));
}

public class GetShareListHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetShareListQuery, ApiResponse<List<ShareListItem>>>
{
    public async Task<ApiResponse<List<ShareListItem>>> Handle(GetShareListQuery q, CancellationToken ct)
    {
        var query = db.Db.Queryable<ReportShare>().Where(s => s.TenantId == tenant.TenantId);
        if (q.TemplateId.HasValue) query = query.Where(s => s.TemplateId == q.TemplateId.Value);
        var list = await query.OrderBy(s => s.CreatedAt, OrderByType.Desc).Take(200).ToListAsync();

        var tplIds = list.Select(s => s.TemplateId).Distinct().ToList();
        var names = tplIds.Count > 0
            ? (await db.Db.Queryable<ReportTemplate>().Where(t => tplIds.Contains(t.Id)).ToListAsync())
              .ToDictionary(t => t.Id, t => t.Name)
            : new Dictionary<int, string>();

        var now = DateTime.UtcNow;
        return ApiResponse<List<ShareListItem>>.Ok(list.Select(s => new ShareListItem(
            s.Id, s.TemplateId, names.GetValueOrDefault(s.TemplateId, $"#{s.TemplateId}"),
            s.Token, s.Name, s.ExpiresAt, s.MaxViews, s.ViewCount, s.AllowExport,
            !string.IsNullOrEmpty(s.PasswordHash),
            s.IsActive && (s.ExpiresAt == null || s.ExpiresAt > now) &&
            (s.MaxViews <= 0 || s.ViewCount < s.MaxViews),
            s.CreatedAt)).ToList());
    }
}

public class RevokeShareHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<RevokeShareCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(RevokeShareCommand cmd, CancellationToken ct)
    {
        await db.Db.Deleteable<ReportShare>()
            .Where(s => s.Id == cmd.Id && s.TenantId == tenant.TenantId)
            .ExecuteCommandAsync();
        return ApiResponse.Ok();
    }
}

public class ResolveShareHandler(IReportDbContext db, ICounterStore counters)
    : IRequestHandler<ResolveShareQuery, ApiResponse<ShareInfo>>
{
    public async Task<ApiResponse<ShareInfo>> Handle(ResolveShareQuery q, CancellationToken ct)
    {
        var share = await db.Db.Queryable<ReportShare>()
            .FirstAsync(s => s.Token == q.Token && s.IsActive);
        if (share == null) return ApiResponse<ShareInfo>.Fail("分享链接不存在或已失效", "SHARE_NOT_FOUND");

        if (share.ExpiresAt.HasValue && share.ExpiresAt < DateTime.UtcNow)
            return ApiResponse<ShareInfo>.Fail("分享链接已过期", "SHARE_EXPIRED");
        if (share.MaxViews > 0 && share.ViewCount >= share.MaxViews)
            return ApiResponse<ShareInfo>.Fail("分享链接访问次数已达上限", "SHARE_LIMIT");

        if (!string.IsNullOrEmpty(share.PasswordHash) && string.IsNullOrEmpty(q.Password))
            return new ApiResponse<ShareInfo>(false, new ShareInfo(
                0, "", "", null, false, share.ExpiresAt, share.ViewCount, share.MaxViews,
                true, null), "该链接需要访问密码", "SHARE_PASSWORD_REQUIRED");

        if (!CreateShareHandler.VerifyPassword(q.Token, q.Password, share.PasswordHash))
            return ApiResponse<ShareInfo>.Fail("访问密码不正确", "SHARE_PASSWORD_INVALID");

        var tpl = await db.Db.Queryable<ReportTemplate>().FirstAsync(t => t.Id == share.TemplateId);
        if (tpl == null || !tpl.IsActive)
            return ApiResponse<ShareInfo>.Fail("报表已停用", "TEMPLATE_NOT_FOUND");

        // 打开分享页即计为一次访问；计数走 ICounterStore，多实例/Redis 下共享，
        // 首个请求会用数据库里的次数作为初始值，避免重启后从 0 重算。
        var viewKey = $"share:views:{share.Token}";
        var viewCount = await counters.TryIncrementAsync(
            viewKey, share.MaxViews, TimeSpan.FromDays(90), share.ViewCount);
        if (viewCount < 0)
            return ApiResponse<ShareInfo>.Fail("分享链接访问次数已达上限", "SHARE_LIMIT");

        try
        {
            await db.Db.Ado.ExecuteCommandAsync(
                "update report_shares set view_count = @count where id = @id and view_count < @count",
                new { count = viewCount, id = share.Id });
        }
        catch { /* 计数失败不影响访问 */ }

        return ApiResponse<ShareInfo>.Ok(new ShareInfo(
            tpl.Id, tpl.Name, tpl.Code, tpl.Description, share.AllowExport,
            share.ExpiresAt, (int)viewCount, share.MaxViews,
            !string.IsNullOrEmpty(share.PasswordHash), tpl.ChartConfig, tpl.SheetConfigs));
    }
}

public class RunShareHandler(
    IReportDbContext db, IReportRunner runner, IDownloadTokenService downloadTokens)
    : IRequestHandler<RunShareQuery, ApiResponse<ReportRunResult>>
{
    public async Task<ApiResponse<ReportRunResult>> Handle(RunShareQuery q, CancellationToken ct)
    {
        var share = await db.Db.Queryable<ReportShare>()
            .FirstAsync(s => s.Token == q.Token && s.IsActive);
        if (share == null) return ApiResponse<ReportRunResult>.Fail("分享链接不存在或已失效", "SHARE_NOT_FOUND");

        if (share.ExpiresAt.HasValue && share.ExpiresAt < DateTime.UtcNow)
            return ApiResponse<ReportRunResult>.Fail("分享链接已过期", "SHARE_EXPIRED");
        // 打开分享页时已把本次访问计入，这里等于上限属于本次允许，只有超出才拒绝
        if (share.MaxViews > 0 && share.ViewCount > share.MaxViews)
            return ApiResponse<ReportRunResult>.Fail("分享链接访问次数已达上限", "SHARE_LIMIT");
        if (!CreateShareHandler.VerifyPassword(q.Token, q.Password, share.PasswordHash))
            return ApiResponse<ReportRunResult>.Fail(
                string.IsNullOrEmpty(q.Password) ? "该链接需要访问密码" : "访问密码不正确",
                string.IsNullOrEmpty(q.Password) ? "SHARE_PASSWORD_REQUIRED" : "SHARE_PASSWORD_INVALID");

        var isExport = q.OutputFormat.Equals("Excel", StringComparison.OrdinalIgnoreCase) ||
                       q.OutputFormat.Equals("Csv", StringComparison.OrdinalIgnoreCase);
        if (isExport && !share.AllowExport)
            return ApiResponse<ReportRunResult>.Fail("该分享未开放导出", "SHARE_EXPORT_DENIED");

        var parameters = DeserializeParameters(share.ParametersJson);

        var result = await runner.RunAsync(new ReportRunOptions(
            share.TemplateId, share.TenantId, parameters,
            isExport ? 0 : q.PageSize, q.PageIndex,
            isExport ? q.OutputFormat : "Json",
            UserName: "分享链接"), ct);

        if (!result.Success || result.Data == null) return result;

        // 匿名访问导出文件：换成短期签名下载地址
        if (isExport && !string.IsNullOrWhiteSpace(result.Data.DownloadUrl))
        {
            var fileName = Path.GetFileName(result.Data.DownloadUrl);
            var token = downloadTokens.CreateToken(fileName, DateTimeOffset.UtcNow.AddMinutes(30));
            result = result with
            {
                Data = result.Data with
                {
                    DownloadUrl = $"/api/reports/download/{Uri.EscapeDataString(fileName)}" +
                                  $"?token={Uri.EscapeDataString(token)}"
                }
            };
        }

        // 访问次数在打开分享页（ResolveShare）时累加，这里不重复计数

        return result;
    }

    /// <summary>把 JSON 里的 JsonElement 还原成 CLR 基础类型（参数绑定需要）</summary>
    private static Dictionary<string, object?> DeserializeParameters(string? json)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var p in doc.RootElement.EnumerateObject())
                result[p.Name] = ToClr(p.Value);
        }
        catch { }
        return result;
    }

    private static object? ToClr(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.TryGetInt64(out var l) ? l
            : e.TryGetDecimal(out var d) ? d : e.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => e.EnumerateArray().Select(ToClr).ToList(),
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => e.GetRawText()
    };
}
