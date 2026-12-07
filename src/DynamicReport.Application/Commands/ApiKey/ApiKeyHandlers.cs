using System.Text.Json;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Application.Security;
using DynamicReport.Domain.Entities;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.ApiKey;

public record ApiKeyListItem(
    int Id, string Name, string KeyPrefix, List<int> TemplateIds,
    List<string> TemplateNames, bool IsActive, DateTime? ExpiresAt,
    DateTime? LastUsedAt, DateTime CreatedAt,
    int RateLimitPerMinute, int DailyQuota, string? IpWhitelist);

public record GetApiKeyListQuery : IRequest<ApiResponse<List<ApiKeyListItem>>>;

public record CreateApiKeyCommand(
    string Name, List<int>? TemplateIds, DateTime? ExpiresAt,
    int RateLimitPerMinute = 60, int DailyQuota = 10000, string? IpWhitelist = null)
    : IRequest<ApiResponse<CreateApiKeyResult>>;
public record CreateApiKeyResult(int Id, string Key, string KeyPrefix);

public record UpdateApiKeyCommand(
    int Id, string Name, List<int>? TemplateIds, bool IsActive, DateTime? ExpiresAt,
    int RateLimitPerMinute = 60, int DailyQuota = 10000, string? IpWhitelist = null)
    : IRequest<ApiResponse>;

public record DeleteApiKeyCommand(int Id) : IRequest<ApiResponse>;

// ===== 用量统计 =====

public record GetApiKeyUsageQuery(int Id, int Days = 7) : IRequest<ApiResponse<ApiKeyUsageResult>>;
public record ApiKeyUsageResult(
    int TotalCalls, int SuccessCalls, int FailedCalls, double AvgDurationMs,
    List<ApiKeyUsageDay> Days);
public record ApiKeyUsageDay(string Date, int Calls, int Failed, double AvgDurationMs);

public sealed class ApiKeyUsageRow
{
    public string Day { get; set; } = "";
    public long Calls { get; set; }
    public long Failed { get; set; }
    public double AvgMs { get; set; }
}

public class GetApiKeyUsageHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetApiKeyUsageQuery, ApiResponse<ApiKeyUsageResult>>
{
    public async Task<ApiResponse<ApiKeyUsageResult>> Handle(GetApiKeyUsageQuery q, CancellationToken ct)
    {
        if (tenant.TenantId == null)
            return ApiResponse<ApiKeyUsageResult>.Fail("需要租户上下文", "TENANT_REQUIRED");

        var key = await db.Db.Queryable<Domain.Entities.ApiKey>()
            .FirstAsync(k => k.Id == q.Id && k.TenantId == tenant.TenantId);
        if (key == null) return ApiResponse<ApiKeyUsageResult>.Fail("密钥不存在", "NOT_FOUND");

        var days = Math.Clamp(q.Days, 1, 90);
        var start = DateTime.UtcNow.Date.AddDays(-(days - 1));

        var rows = await db.Db.Ado.SqlQueryAsync<ApiKeyUsageRow>(
            """
            select to_char(created_at, 'YYYY-MM-DD') as "Day",
                   count(*) as "Calls",
                   sum(case when status_code >= 400 then 1 else 0 end) as "Failed",
                   coalesce(avg(duration_ms), 0) as "AvgMs"
            from api_key_usages
            where api_key_id = @id and tenant_id = @tenantId and created_at >= @start
            group by 1
            order by 1
            """,
            new { id = q.Id, tenantId = tenant.TenantId.Value, start });

        // 补齐没有调用的日期，前端画曲线更直观
        var map = rows.ToDictionary(r => r.Day, r => r);
        var dayList = new List<ApiKeyUsageDay>();
        for (var i = 0; i < days; i++)
        {
            var date = start.AddDays(i).ToString("yyyy-MM-dd");
            map.TryGetValue(date, out var row);
            dayList.Add(new ApiKeyUsageDay(
                date,
                (int)(row?.Calls ?? 0),
                (int)(row?.Failed ?? 0),
                Math.Round(row?.AvgMs ?? 0, 1)));
        }

        var total = dayList.Sum(d => d.Calls);
        var failed = dayList.Sum(d => d.Failed);
        var avg = total > 0
            ? Math.Round(dayList.Sum(d => d.AvgDurationMs * d.Calls) / total, 1)
            : 0;

        return ApiResponse<ApiKeyUsageResult>.Ok(
            new ApiKeyUsageResult(total, total - failed, failed, avg, dayList));
    }
}

public class GetApiKeyListHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetApiKeyListQuery, ApiResponse<List<ApiKeyListItem>>>
{
    public async Task<ApiResponse<List<ApiKeyListItem>>> Handle(GetApiKeyListQuery q, CancellationToken ct)
    {
        if (tenant.TenantId == null)
            return ApiResponse<List<ApiKeyListItem>>.Fail("需要租户上下文", "TENANT_REQUIRED");

        var keys = await db.Db.Queryable<Domain.Entities.ApiKey>()
            .Where(k => k.TenantId == tenant.TenantId)
            .OrderByDescending(k => k.CreatedAt)
            .ToListAsync();

        var allIds = keys.SelectMany(k => ParseIds(k.TemplateIds)).Distinct().ToList();
        var names = allIds.Count > 0
            ? (await db.Db.Queryable<ReportTemplate>()
                    .Where(t => t.TenantId == tenant.TenantId && allIds.Contains(t.Id))
                    .ToListAsync())
              .ToDictionary(t => t.Id, t => t.Name)
            : new Dictionary<int, string>();

        var items = keys.Select(k =>
        {
            var ids = ParseIds(k.TemplateIds);
            return new ApiKeyListItem(
                k.Id, k.Name, k.KeyPrefix, ids,
                ids.Select(id => names.GetValueOrDefault(id, $"#{id}")).ToList(),
                k.IsActive, k.ExpiresAt, k.LastUsedAt, k.CreatedAt,
                k.RateLimitPerMinute, k.DailyQuota, k.IpWhitelist);
        }).ToList();

        return ApiResponse<List<ApiKeyListItem>>.Ok(items);
    }

    internal static List<int> ParseIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<int>();
        try { return JsonSerializer.Deserialize<List<int>>(json) ?? new List<int>(); }
        catch { return new List<int>(); }
    }
}

public class CreateApiKeyHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<CreateApiKeyCommand, ApiResponse<CreateApiKeyResult>>
{
    public async Task<ApiResponse<CreateApiKeyResult>> Handle(CreateApiKeyCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null)
            return ApiResponse<CreateApiKeyResult>.Fail("需要租户上下文", "TENANT_REQUIRED");
        if (string.IsNullOrWhiteSpace(cmd.Name))
            return ApiResponse<CreateApiKeyResult>.Fail("请填写密钥名称", "VALIDATION_ERROR");

        var ids = await NormalizeTemplateIdsAsync(db, tenant.TenantId.Value, cmd.TemplateIds);
        var (key, prefix, hash) = ApiKeyGenerator.Create();

        var entity = new Domain.Entities.ApiKey
        {
            TenantId = tenant.TenantId.Value,
            Name = cmd.Name.Trim(),
            KeyPrefix = prefix,
            KeyHash = hash,
            TemplateIds = ids.Count > 0 ? JsonSerializer.Serialize(ids) : null,
            IsActive = true,
            ExpiresAt = cmd.ExpiresAt,
            CreatedBy = user.Id > 0 ? user.Id : null,
            RateLimitPerMinute = cmd.RateLimitPerMinute > 0 ? cmd.RateLimitPerMinute : 60,
            DailyQuota = cmd.DailyQuota > 0 ? cmd.DailyQuota : 10000,
            IpWhitelist = string.IsNullOrWhiteSpace(cmd.IpWhitelist) ? null : cmd.IpWhitelist.Trim(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        await db.InsertAsync(entity);

        return ApiResponse<CreateApiKeyResult>.Ok(new CreateApiKeyResult(entity.Id, key, prefix));
    }

    internal static async Task<List<int>> NormalizeTemplateIdsAsync(
        IReportDbContext db, int tenantId, List<int>? templateIds)
    {
        if (templateIds == null || templateIds.Count == 0) return new List<int>();
        var valid = (await db.Db.Queryable<ReportTemplate>()
                .Where(t => t.TenantId == tenantId && templateIds.Contains(t.Id))
                .Select(t => t.Id)
                .ToListAsync())
            .ToHashSet();
        return templateIds.Where(valid.Contains).Distinct().ToList();
    }
}

public class UpdateApiKeyHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<UpdateApiKeyCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(UpdateApiKeyCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse.Fail("需要租户上下文", "TENANT_REQUIRED");
        if (string.IsNullOrWhiteSpace(cmd.Name)) return ApiResponse.Fail("请填写密钥名称", "VALIDATION_ERROR");

        var entity = await db.Db.Queryable<Domain.Entities.ApiKey>()
            .FirstAsync(k => k.Id == cmd.Id && k.TenantId == tenant.TenantId);
        if (entity == null) return ApiResponse.Fail("密钥不存在", "NOT_FOUND");

        var ids = await CreateApiKeyHandler.NormalizeTemplateIdsAsync(db, tenant.TenantId.Value, cmd.TemplateIds);
        entity.Name = cmd.Name.Trim();
        entity.TemplateIds = ids.Count > 0 ? JsonSerializer.Serialize(ids) : null;
        entity.IsActive = cmd.IsActive;
        entity.ExpiresAt = cmd.ExpiresAt;
        entity.RateLimitPerMinute = cmd.RateLimitPerMinute > 0 ? cmd.RateLimitPerMinute : 60;
        entity.DailyQuota = cmd.DailyQuota > 0 ? cmd.DailyQuota : 10000;
        entity.IpWhitelist = string.IsNullOrWhiteSpace(cmd.IpWhitelist) ? null : cmd.IpWhitelist.Trim();
        entity.UpdatedAt = DateTime.UtcNow;
        await db.UpdateAsync(entity);
        return ApiResponse.Ok();
    }
}

public class DeleteApiKeyHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<DeleteApiKeyCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(DeleteApiKeyCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse.Fail("需要租户上下文", "TENANT_REQUIRED");
        var rows = await db.Db.Deleteable<Domain.Entities.ApiKey>()
            .Where(k => k.Id == cmd.Id && k.TenantId == tenant.TenantId)
            .ExecuteCommandAsync();
        return rows > 0 ? ApiResponse.Ok() : ApiResponse.Fail("密钥不存在", "NOT_FOUND");
    }
}
