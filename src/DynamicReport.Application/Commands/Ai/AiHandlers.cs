using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DynamicReport.Application.Dtos;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using MediatR;
using SqlSugar;

namespace DynamicReport.Application.Commands.Ai;

// ============================================================
// AI Provider
// ============================================================

public record AiProviderListItem(
    int Id, string Name, AiProviderType ProviderType, string? EndpointUrl,
    string ModelName, int MaxTokens, decimal Temperature,
    bool IsDefault, bool IsActive, bool HasApiKey, DateTime UpdatedAt);

public record AiProviderDetail(
    int Id, string Name, AiProviderType ProviderType, string? EndpointUrl,
    string ModelName, int MaxTokens, decimal Temperature, string? SystemPrompt,
    bool IsDefault, bool IsActive, bool HasApiKey);

public record GetAiProviderListQuery : IRequest<ApiResponse<List<AiProviderListItem>>>;

public record GetAiProviderDetailQuery(int Id) : IRequest<ApiResponse<AiProviderDetail>>;

public record SaveAiProviderCommand(
    int? Id, string Name, AiProviderType ProviderType, string? EndpointUrl,
    string? ApiKey, string ModelName, int MaxTokens = 4096,
    decimal Temperature = 0.3m, string? SystemPrompt = null,
    bool IsDefault = false, bool IsActive = true)
    : IRequest<ApiResponse<int>>;

public record DeleteAiProviderCommand(int Id) : IRequest<ApiResponse>;

public record TestAiProviderCommand(
    AiProviderType ProviderType, string? EndpointUrl, string? ApiKey, string ModelName)
    : IRequest<ApiResponse<AiTestResult>>;
public record AiTestResult(bool Success, string? Message, long ElapsedMs);

// ---- Handlers ----

public class GetAiProviderListHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetAiProviderListQuery, ApiResponse<List<AiProviderListItem>>>
{
    public async Task<ApiResponse<List<AiProviderListItem>>> Handle(GetAiProviderListQuery q, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse<List<AiProviderListItem>>.Fail("需要租户上下文", "NO_TENANT");

        var list = await db.Db.Queryable<AiProvider>()
            .Where(p => p.TenantId == tenant.TenantId)
            .OrderByDescending(p => p.IsDefault)
            .OrderBy(p => p.Id)
            .ToListAsync();

        return ApiResponse<List<AiProviderListItem>>.Ok(list.Select(p => new AiProviderListItem(
            p.Id, p.Name, p.ProviderType, p.EndpointUrl, p.ModelName,
            p.MaxTokens, p.Temperature, p.IsDefault, p.IsActive,
            !string.IsNullOrEmpty(p.ApiKey), p.UpdatedAt)).ToList());
    }
}

public class GetAiProviderDetailHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetAiProviderDetailQuery, ApiResponse<AiProviderDetail>>
{
    public async Task<ApiResponse<AiProviderDetail>> Handle(GetAiProviderDetailQuery q, CancellationToken ct)
    {
        var p = await db.Db.Queryable<AiProvider>()
            .FirstAsync(x => x.Id == q.Id && x.TenantId == tenant.TenantId);
        if (p == null) return ApiResponse<AiProviderDetail>.Fail("配置不存在", "NOT_FOUND");

        return ApiResponse<AiProviderDetail>.Ok(new AiProviderDetail(
            p.Id, p.Name, p.ProviderType, p.EndpointUrl, p.ModelName,
            p.MaxTokens, p.Temperature, p.SystemPrompt, p.IsDefault, p.IsActive,
            !string.IsNullOrEmpty(p.ApiKey)));
    }
}

public class SaveAiProviderHandler(IReportDbContext db, ICurrentTenant tenant, ISecretProtector protector)
    : IRequestHandler<SaveAiProviderCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(SaveAiProviderCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse<int>.Fail("需要租户上下文", "NO_TENANT");

        if (string.IsNullOrWhiteSpace(cmd.Name))
            return ApiResponse<int>.Fail("名称不能为空", "VALIDATION");
        if (string.IsNullOrWhiteSpace(cmd.ModelName))
            return ApiResponse<int>.Fail("模型名不能为空", "VALIDATION");

        AiProvider entity;
        if (cmd.Id is > 0)
        {
            entity = await db.Db.Queryable<AiProvider>()
                .FirstAsync(p => p.Id == cmd.Id.Value && p.TenantId == tenant.TenantId);
            if (entity == null) return ApiResponse<int>.Fail("配置不存在", "NOT_FOUND");

            entity.Name = cmd.Name.Trim();
            entity.ProviderType = cmd.ProviderType;
            entity.EndpointUrl = cmd.EndpointUrl?.Trim();
            entity.ModelName = cmd.ModelName.Trim();
            entity.MaxTokens = cmd.MaxTokens;
            entity.Temperature = cmd.Temperature;
            entity.SystemPrompt = cmd.SystemPrompt;
            entity.IsDefault = cmd.IsDefault;
            entity.IsActive = cmd.IsActive;
            entity.UpdatedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(cmd.ApiKey)) entity.ApiKey = protector.Encrypt(cmd.ApiKey.Trim());

            await db.UpdateAsync(entity);
        }
        else
        {
            entity = new AiProvider
            {
                TenantId = tenant.TenantId.Value,
                Name = cmd.Name.Trim(),
                ProviderType = cmd.ProviderType,
                EndpointUrl = cmd.EndpointUrl?.Trim(),
                ApiKey = protector.Encrypt(cmd.ApiKey?.Trim()),
                ModelName = cmd.ModelName.Trim(),
                MaxTokens = cmd.MaxTokens,
                Temperature = cmd.Temperature,
                SystemPrompt = cmd.SystemPrompt,
                IsDefault = cmd.IsDefault,
                IsActive = cmd.IsActive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            await db.InsertAsync(entity);
        }

        // 保证同租户只有一个默认
        if (entity.IsDefault)
        {
            await db.Db.Updateable<AiProvider>()
                .SetColumns(p => new AiProvider { IsDefault = false })
                .Where(p => p.TenantId == tenant.TenantId && p.Id != entity.Id)
                .ExecuteCommandAsync();
        }

        return ApiResponse<int>.Ok(entity.Id);
    }
}

public class DeleteAiProviderHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<DeleteAiProviderCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(DeleteAiProviderCommand cmd, CancellationToken ct)
    {
        var n = await db.Db.Deleteable<AiProvider>()
            .Where(p => p.Id == cmd.Id && p.TenantId == tenant.TenantId)
            .ExecuteCommandAsync();
        return n > 0 ? ApiResponse.Ok() : ApiResponse.Fail("配置不存在", "NOT_FOUND");
    }
}

public class TestAiProviderHandler : IRequestHandler<TestAiProviderCommand, ApiResponse<AiTestResult>>
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<ApiResponse<AiTestResult>> Handle(TestAiProviderCommand cmd, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var baseUrl = ResolveBaseUrl(cmd.ProviderType, cmd.EndpointUrl);
            if (string.IsNullOrWhiteSpace(baseUrl))
                return ApiResponse<AiTestResult>.Ok(new AiTestResult(false, "请填写 Endpoint URL", 0));

            var url = baseUrl.TrimEnd('/') + "/chat/completions";
            var payload = new
            {
                model = cmd.ModelName,
                messages = new[] { new { role = "user", content = "ping" } },
                max_tokens = 8,
                stream = false
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            if (!string.IsNullOrWhiteSpace(cmd.ApiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cmd.ApiKey);

            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            sw.Stop();

            if (resp.IsSuccessStatusCode)
                return ApiResponse<AiTestResult>.Ok(new AiTestResult(true, "连接成功", sw.ElapsedMilliseconds));

            var brief = body.Length > 300 ? body[..300] : body;
            return ApiResponse<AiTestResult>.Ok(new AiTestResult(false, $"HTTP {(int)resp.StatusCode}: {brief}", sw.ElapsedMilliseconds));
        }
        catch (Exception ex)
        {
            sw.Stop();
            return ApiResponse<AiTestResult>.Ok(new AiTestResult(false, ex.Message, sw.ElapsedMilliseconds));
        }
    }

    public static string? ResolveBaseUrl(AiProviderType type, string? endpoint) => type switch
    {
        AiProviderType.OpenAi => string.IsNullOrWhiteSpace(endpoint) ? "https://api.openai.com/v1" : endpoint,
        AiProviderType.DeepSeek => string.IsNullOrWhiteSpace(endpoint) ? "https://api.deepseek.com/v1" : endpoint,
        AiProviderType.Ollama => string.IsNullOrWhiteSpace(endpoint) ? "http://localhost:11434/v1" : endpoint,
        _ => endpoint
    };
}

/// <summary>获取服务商可用模型列表（OpenAI 兼容 /models，Ollama 兼容 /api/tags）</summary>
public record ListAiModelsCommand(AiProviderType ProviderType, string? EndpointUrl, string? ApiKey)
    : IRequest<ApiResponse<List<string>>>;

public class ListAiModelsHandler : IRequestHandler<ListAiModelsCommand, ApiResponse<List<string>>>
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    public async Task<ApiResponse<List<string>>> Handle(ListAiModelsCommand cmd, CancellationToken ct)
    {
        var baseUrl = TestAiProviderHandler.ResolveBaseUrl(cmd.ProviderType, cmd.EndpointUrl);
        if (string.IsNullOrWhiteSpace(baseUrl))
            return ApiResponse<List<string>>.Fail("请先填写 Endpoint URL", "VALIDATION");

        var baseClean = baseUrl.TrimEnd('/');
        var models = await TryFetchAsync(baseClean + "/models", cmd.ApiKey, ct);
        if (models == null && cmd.ProviderType == AiProviderType.Ollama)
        {
            var origin = baseClean.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? baseClean[..^3] : baseClean;
            models = await TryFetchAsync(origin + "/api/tags", cmd.ApiKey, ct);
        }

        if (models == null)
            return ApiResponse<List<string>>.Fail("获取模型失败，请检查 Endpoint 与 API Key 是否正确", "AI_HTTP_ERROR");

        return ApiResponse<List<string>>.Ok(models);
    }

    private static async Task<List<string>?> TryFetchAsync(string url, string? apiKey, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(apiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;

            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var result = new List<string>();

            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                    Collect(data, "id", result);
                else if (root.TryGetProperty("models", out var ms) && ms.ValueKind == JsonValueKind.Array)
                    Collect(ms, "name", result);
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                Collect(root, "id", result);
            }

            return result.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
        }
        catch
        {
            return null;
        }
    }

    private static void Collect(JsonElement arr, string key, List<string> result)
    {
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var s = item.GetString();
                if (!string.IsNullOrWhiteSpace(s)) result.Add(s);
            }
            else if (item.ValueKind == JsonValueKind.Object &&
                     item.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
            {
                var s = v.GetString();
                if (!string.IsNullOrWhiteSpace(s)) result.Add(s);
            }
        }
    }
}

// ============================================================
// AI 生成报表模板
// ============================================================

public record AiGenerateTemplateCommand(
    int DataSourceId,
    string Description,
    string? TableName = null,
    int? AiProviderId = null,
    List<string>? TableNames = null)
    : IRequest<ApiResponse<AiGenerateTemplateResult>>;

public record AiGenerateTemplateResult(
    string Sql, string SuggestedName, string SuggestedCode,
    string? Explanation, List<string> Parameters, long ElapsedMs, string? RawResponse);

public class AiGenerateTemplateHandler(
    IReportDbContext db, ICurrentTenant tenant, ICurrentUser user, ISecretProtector protector)
    : IRequestHandler<AiGenerateTemplateCommand, ApiResponse<AiGenerateTemplateResult>>
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(360) };

    public async Task<ApiResponse<AiGenerateTemplateResult>> Handle(AiGenerateTemplateCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse<AiGenerateTemplateResult>.Fail("需要租户上下文", "NO_TENANT");
        if (string.IsNullOrWhiteSpace(cmd.Description))
            return ApiResponse<AiGenerateTemplateResult>.Fail("请填写报表需求描述", "VALIDATION");

        var ds = await db.Db.Queryable<Domain.Entities.DataSource>()
            .FirstAsync(d => d.Id == cmd.DataSourceId && d.TenantId == tenant.TenantId);
        if (ds == null) return ApiResponse<AiGenerateTemplateResult>.Fail("数据源不存在", "NOT_FOUND");

        // 选择 AI 配置
        AiProvider? ai = cmd.AiProviderId is > 0
            ? await db.Db.Queryable<AiProvider>().FirstAsync(p => p.Id == cmd.AiProviderId && p.TenantId == tenant.TenantId && p.IsActive)
            : await db.Db.Queryable<AiProvider>().FirstAsync(p => p.TenantId == tenant.TenantId && p.IsActive && p.IsDefault);

        ai ??= await db.Db.Queryable<AiProvider>().FirstAsync(p => p.TenantId == tenant.TenantId && p.IsActive);
        if (ai == null)
            return ApiResponse<AiGenerateTemplateResult>.Fail("尚未配置 AI Provider，请先到『AI 配置』添加", "NO_AI_PROVIDER");

        // 库中 Key 可能是加密存储的，调用第三方前先解密
        if (!string.IsNullOrWhiteSpace(ai.ApiKey)) ai.ApiKey = protector.Decrypt(ai.ApiKey);

        // 组装库结构上下文
        var tables = await db.Db.Queryable<DataSourceMetadata>()
            .Where(m => m.DataSourceId == ds.Id && m.MetadataType == MetadataType.Table)
            .Select(m => m.ObjectName).ToListAsync();

        // 限定表：支持多选（TableNames），同时兼容旧的单个 TableName
        var limitTables = new List<string>();
        if (!string.IsNullOrWhiteSpace(cmd.TableName)) limitTables.Add(cmd.TableName.Trim());
        if (cmd.TableNames is { Count: > 0 })
            limitTables.AddRange(cmd.TableNames
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim()));
        limitTables = limitTables.Distinct().ToList();

        var colQuery = db.Db.Queryable<DataSourceMetadata>()
            .Where(m => m.DataSourceId == ds.Id && m.MetadataType == MetadataType.Column);
        if (limitTables.Count > 0)
            colQuery = colQuery.Where(m => limitTables.Contains(m.ObjectName));

        var cols = await colQuery
            .Select(m => new { m.ObjectName, m.ColumnName, m.DataType, m.ColumnKey, m.Description })
            .ToListAsync();

        if (cols.Count == 0)
            return ApiResponse<AiGenerateTemplateResult>.Fail(
                "该数据源还没有元数据，请先在数据源页面点击『刷新元数据』", "NO_METADATA");

        var schemaText = new StringBuilder();
        var tableNames = cols.Select(c => c.ObjectName).Distinct().ToList();
        var url = TestAiProviderHandler.ResolveBaseUrl(ai.ProviderType, ai.EndpointUrl)!.TrimEnd('/') + "/chat/completions";
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // 大库（表很多）先把表名交给模型挑出相关表，再只发送这些表的字段：
        // 否则整库结构会撑爆上下文，生成动辄几分钟甚至超时
        var useTables = tableNames;
        if (limitTables.Count == 0 && tableNames.Count > 40)
        {
            var picked = await PickRelevantTablesAsync(url, ai, tableNames, cmd.Description, ct);
            if (picked is { Count: > 0 })
            {
                useTables = picked;
                schemaText.AppendLine($"（库中共 {tableNames.Count} 张表，已自动挑选 {picked.Count} 张相关表）");
            }
            else
            {
                useTables = tableNames.Take(40).ToList();
                schemaText.AppendLine($"（库中共 {tableNames.Count} 张表，本次仅提供前 {useTables.Count} 张，可用「限定表」精确指定）");
            }
        }

        foreach (var g in cols.Where(c => useTables.Contains(c.ObjectName))
                              .GroupBy(c => c.ObjectName).OrderBy(g => g.Key))
        {
            schemaText.AppendLine($"表 {g.Key}:");
            foreach (var c in g.Take(40))
            {
                // 带上数据库里的中文注释，AI 才能理解英文表名的业务含义
                var note = string.IsNullOrWhiteSpace(c.Description) ? "" : $"  // {c.Description}";
                schemaText.AppendLine($"  - {c.ColumnName} {c.DataType}{(string.IsNullOrEmpty(c.ColumnKey) ? "" : " [PK]")}{note}");
            }
        }

        var system = ai.SystemPrompt;
        if (string.IsNullOrWhiteSpace(system))
        {
            system = """
你是资深数据报表 SQL 专家。根据用户需求与给定的数据库结构，生成一条只读查询 SQL。
严格要求：
1. 只使用下面列出的表和字段，不要编造；
2. 只能生成 SELECT 或 WITH 开头的查询，禁止任何写操作；
3. 参数使用 @ParamName 形式（不要用 ? 或 :name），便于报表系统替换；
4. 字段别名使用英文，语义清晰；
5. 只返回 JSON，不要包含 markdown 代码块。JSON 结构：
{"sql":"...","name":"中文报表名","code":"UPPER_SNAKE_CODE","explanation":"一句话说明","parameters":["@startDate","@endDate"]}
""";
        }

        var userPrompt = $"""
数据库类型: {ds.DbType}
可用结构:
{schemaText}

用户需求: {cmd.Description}
""";

        try
        {
            // 推理类模型（reasoning_content）会把 max_tokens 用在思考上，正文为空且 finish_reason=length，
            // 自动按 2 倍逐级放大 Token 重试（上限 16384），避免用户只看到“未返回有效内容”。
            var (content, finishReason) = await ChatWithAutoRetryAsync(url, ai, system, userPrompt, ai.MaxTokens, ct);

            if (string.IsNullOrWhiteSpace(content))
            {
                var hint = finishReason == "length"
                    ? "AI 输出被最大 Token 截断，已自动放大 Token 重试仍未完成。请到「AI 配置」把最大 Token 调到 8192 / 16384，或改用 deepseek-chat 这类非推理模型"
                    : $"AI 未返回有效内容（finish_reason={finishReason ?? "unknown"}），可点击「测试连通性」确认模型是否正常响应";
                await WriteGenLog(ai.Id, ds.Id, cmd.Description, null, false, hint);
                return ApiResponse<AiGenerateTemplateResult>.Fail(hint, "AI_EMPTY");
            }

            var parsed = ParseAiJson(content);
            if (parsed == null)
            {
                // 兜底：把整段当 SQL
                var sql = content.Trim();
                if (!(sql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) ||
                      sql.StartsWith("WITH", StringComparison.OrdinalIgnoreCase)))
                    return ApiResponse<AiGenerateTemplateResult>.Fail("AI 返回内容无法解析为 SQL", "AI_PARSE_ERROR");

                var paramsList = ExtractParams(sql);
                await WriteGenLog(ai.Id, ds.Id, cmd.Description, sql, true, null);
                return ApiResponse<AiGenerateTemplateResult>.Ok(new AiGenerateTemplateResult(
                    sql, "AI 生成报表", "AI_" + DateTime.Now.ToString("yyyyMMddHHmmss"),
                    null, paramsList, sw.ElapsedMilliseconds, content));
            }

            var finalSql = parsed["sql"]?.ToString() ?? "";
            var unsafeSql = Security.SqlGuard.Validate(finalSql);
            if (unsafeSql != null)
            {
                await WriteGenLog(ai.Id, ds.Id, cmd.Description, finalSql, false, unsafeSql);
                return ApiResponse<AiGenerateTemplateResult>.Fail($"AI 生成的 SQL 不合规：{unsafeSql}", "AI_UNSAFE_SQL");
            }

            var ps = ExtractParams(finalSql);
            await WriteGenLog(ai.Id, ds.Id, cmd.Description, finalSql, true, null);

            var aiName = parsed["name"]?.ToString();
            if (string.IsNullOrWhiteSpace(aiName)) aiName = "AI 生成报表";
            var aiCode = parsed["code"]?.ToString();
            if (string.IsNullOrWhiteSpace(aiCode)) aiCode = "AI_" + DateTime.Now.ToString("yyyyMMddHHmmss");

            return ApiResponse<AiGenerateTemplateResult>.Ok(new AiGenerateTemplateResult(
                finalSql, aiName, aiCode,
                parsed["explanation"]?.ToString(),
                ps, sw.ElapsedMilliseconds, content));
        }
        catch (Exception ex)
        {
            sw.Stop();
            await WriteGenLog(ai.Id, ds.Id, cmd.Description, null, false, ex.Message);
            return ApiResponse<AiGenerateTemplateResult>.Fail($"调用 AI 失败: {ex.Message}", "AI_ERROR");
        }
    }

    private async Task WriteGenLog(int aiId, int dsId, string prompt, string? result, bool ok, string? err)
    {
        try
        {
            await db.InsertAsync(new AiGenerationLog
            {
                TenantId = tenant.TenantId!.Value,
                AiProviderId = aiId,
                Prompt = prompt,
                SqlPreview = result,
                Success = ok,
                ErrorMessage = err,
                CreatedAt = DateTime.UtcNow
            });
        }
        catch { }
    }

    /// <summary>按 max_tokens 逐级放大重试：推理模型正文为空且 finish_reason=length 时，2 倍扩容直到 16384</summary>
    private static async Task<(string? Content, string? FinishReason)> ChatWithAutoRetryAsync(
        string url, AiProvider ai, string system, string userPrompt, int initialTokens, CancellationToken ct)
    {
        var tokens = Math.Max(initialTokens, 512);
        while (true)
        {
            var r = await ChatAsync(url, ai, system, userPrompt, tokens, ct);
            if (!string.IsNullOrWhiteSpace(r.Content)) return r;
            if (r.FinishReason != "length" || tokens >= 16384) return r;
            // 直接跳到 4 倍（4096 → 16384），少一轮等待
            tokens = Math.Min(tokens * 4, 16384);
        }
    }

    /// <summary>调用一次 chat/completions，返回正文与 finish_reason</summary>
    private static async Task<(string? Content, string? FinishReason)> ChatAsync(
        string url, AiProvider ai, string system, string userPrompt, int maxTokens, CancellationToken ct)
    {
        var payload = new
        {
            model = ai.ModelName,
            temperature = (double)ai.Temperature,
            max_tokens = maxTokens,
            stream = false,
            messages = new object[]
            {
                new { role = "system", content = system },
                new { role = "user", content = userPrompt }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        if (!string.IsNullOrWhiteSpace(ai.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ai.ApiKey);

        using var resp = await Http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"AI 服务返回 HTTP {(int)resp.StatusCode}: {(body.Length > 300 ? body[..300] : body)}");

        return ExtractContent(body);
    }

    private static (string? Content, string? FinishReason) ExtractContent(string body)
    {
        try
        {
            var node = JsonNode.Parse(body);
            var choice = node?["choices"]?[0];
            var message = choice?["message"]?["content"];

            string? content;
            // 新版 OpenAI 协议 content 可能是 [{type:"text",text:"..."}] 数组
            if (message is JsonArray parts)
                content = string.Concat(parts.Select(p => p?["text"]?.ToString()).Where(t => !string.IsNullOrEmpty(t)));
            else
                content = message?.ToString();

            return (content, choice?["finish_reason"]?.ToString());
        }
        catch
        {
            return (null, null);
        }
    }

    /// <summary>表很多时，先用一次小请求让模型挑选相关表</summary>
    private static async Task<List<string>?> PickRelevantTablesAsync(
        string url, AiProvider ai, List<string> tableNames, string description, CancellationToken ct)
    {
        const string system = "你是数据库分析助手。根据用户需求，从给定表名中挑选最相关的表（最多 15 张）。只输出 JSON：{\"tables\":[\"表名\"]}，不要解释。";
        var userPrompt = $"用户需求: {description}\n\n表名列表:\n{string.Join("\n", tableNames)}";

        try
        {
            var (content, _) = await ChatWithAutoRetryAsync(url, ai, system, userPrompt, 8192, ct);
            if (string.IsNullOrWhiteSpace(content)) return null;

            var parsed = ParseAiJson(content);
            if (parsed?["tables"] is not JsonArray arr) return null;

            var valid = tableNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var picked = arr.Select(x => x?.ToString())
                .Where(x => !string.IsNullOrWhiteSpace(x) && valid.Contains(x!))
                .Select(x => x!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(15)
                .ToList();
            return picked.Count > 0 ? picked : null;
        }
        catch
        {
            return null;
        }
    }

    private static JsonNode? ParseAiJson(string content)
    {
        var s = content.Trim();
        if (s.StartsWith("```"))
        {
            var i = s.IndexOf('\n');
            if (i > 0) s = s[(i + 1)..];
            var end = s.LastIndexOf("```", StringComparison.Ordinal);
            if (end > 0) s = s[..end];
            s = s.Trim();
        }
        var start = s.IndexOf('{');
        var stop = s.LastIndexOf('}');
        if (start < 0 || stop <= start) return null;
        try { return JsonNode.Parse(s[start..(stop + 1)]); }
        catch { return null; }
    }

    private static List<string> ExtractParams(string sql)
    {
        var ms = System.Text.RegularExpressions.Regex.Matches(sql, @"(?<![@a-zA-Z0-9_])@([a-zA-Z_][a-zA-Z0-9_]*)");
        return ms.Select(m => "@" + m.Groups[1].Value).Distinct().ToList();
    }
}

// ============================================================
// 外部 MCP Server 配置
// ============================================================

public record McpServerListItem(
    int Id, string Name, string Transport, string? EndpointUrl,
    bool HasAuth, bool IsActive, string? Description, DateTime UpdatedAt);

public record GetMcpServerListQuery : IRequest<ApiResponse<List<McpServerListItem>>>;

public record GetMcpServerDetailQuery(int Id) : IRequest<ApiResponse<McpServerDetail>>;
public record McpServerDetail(
    int Id, string Name, string Transport, string? EndpointUrl,
    string? AuthHeader, bool HasAuthToken, string? Description, bool IsActive);

public record SaveMcpServerCommand(
    int? Id, string Name, string Transport, string? EndpointUrl,
    string? AuthHeader = null, string? AuthToken = null,
    string? Description = null, bool IsActive = true)
    : IRequest<ApiResponse<int>>;

public record DeleteMcpServerCommand(int Id) : IRequest<ApiResponse>;

public class GetMcpServerListHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetMcpServerListQuery, ApiResponse<List<McpServerListItem>>>
{
    public async Task<ApiResponse<List<McpServerListItem>>> Handle(GetMcpServerListQuery q, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse<List<McpServerListItem>>.Fail("需要租户上下文", "NO_TENANT");

        var list = await db.Db.Queryable<ExternalMcpServer>()
            .Where(s => s.TenantId == tenant.TenantId)
            .OrderBy(s => s.Id)
            .ToListAsync();

        return ApiResponse<List<McpServerListItem>>.Ok(list.Select(s => new McpServerListItem(
            s.Id, s.Name, s.Transport, s.EndpointUrl,
            !string.IsNullOrEmpty(s.AuthToken), s.IsActive, s.Description, s.UpdatedAt)).ToList());
    }
}

public class GetMcpServerDetailHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<GetMcpServerDetailQuery, ApiResponse<McpServerDetail>>
{
    public async Task<ApiResponse<McpServerDetail>> Handle(GetMcpServerDetailQuery q, CancellationToken ct)
    {
        var s = await db.Db.Queryable<ExternalMcpServer>()
            .FirstAsync(x => x.Id == q.Id && x.TenantId == tenant.TenantId);
        if (s == null) return ApiResponse<McpServerDetail>.Fail("配置不存在", "NOT_FOUND");

        return ApiResponse<McpServerDetail>.Ok(new McpServerDetail(
            s.Id, s.Name, s.Transport, s.EndpointUrl, s.AuthHeader,
            !string.IsNullOrEmpty(s.AuthToken), s.Description, s.IsActive));
    }
}

public class SaveMcpServerHandler(IReportDbContext db, ICurrentTenant tenant, ISecretProtector protector)
    : IRequestHandler<SaveMcpServerCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(SaveMcpServerCommand cmd, CancellationToken ct)
    {
        if (tenant.TenantId == null) return ApiResponse<int>.Fail("需要租户上下文", "NO_TENANT");
        if (string.IsNullOrWhiteSpace(cmd.Name)) return ApiResponse<int>.Fail("名称不能为空", "VALIDATION");
        if (string.IsNullOrWhiteSpace(cmd.EndpointUrl)) return ApiResponse<int>.Fail("Endpoint URL 不能为空", "VALIDATION");

        ExternalMcpServer entity;
        if (cmd.Id is > 0)
        {
            entity = await db.Db.Queryable<ExternalMcpServer>()
                .FirstAsync(s => s.Id == cmd.Id.Value && s.TenantId == tenant.TenantId);
            if (entity == null) return ApiResponse<int>.Fail("配置不存在", "NOT_FOUND");

            entity.Name = cmd.Name.Trim();
            entity.Transport = cmd.Transport;
            entity.EndpointUrl = cmd.EndpointUrl!.Trim();
            entity.AuthHeader = cmd.AuthHeader;
            if (!string.IsNullOrWhiteSpace(cmd.AuthToken)) entity.AuthToken = protector.Encrypt(cmd.AuthToken.Trim());
            entity.Description = cmd.Description;
            entity.IsActive = cmd.IsActive;
            entity.UpdatedAt = DateTime.UtcNow;
            await db.UpdateAsync(entity);
        }
        else
        {
            entity = new ExternalMcpServer
            {
                TenantId = tenant.TenantId.Value,
                Name = cmd.Name.Trim(),
                Transport = cmd.Transport,
                EndpointUrl = cmd.EndpointUrl!.Trim(),
                AuthHeader = cmd.AuthHeader,
                AuthToken = protector.Encrypt(cmd.AuthToken?.Trim()),
                Description = cmd.Description,
                IsActive = cmd.IsActive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            await db.InsertAsync(entity);
        }

        return ApiResponse<int>.Ok(entity.Id);
    }
}

public class DeleteMcpServerHandler(IReportDbContext db, ICurrentTenant tenant)
    : IRequestHandler<DeleteMcpServerCommand, ApiResponse>
{
    public async Task<ApiResponse> Handle(DeleteMcpServerCommand cmd, CancellationToken ct)
    {
        var n = await db.Db.Deleteable<ExternalMcpServer>()
            .Where(s => s.Id == cmd.Id && s.TenantId == tenant.TenantId)
            .ExecuteCommandAsync();
        return n > 0 ? ApiResponse.Ok() : ApiResponse.Fail("配置不存在", "NOT_FOUND");
    }
}

// ============================================================
// 执行日志
// ============================================================

public record ExecutionLogListItem(
    long Id, int TemplateId, string? TemplateName, string? TemplateCode,
    int? ExecutedBy, string? ExecutedByName, int? RowCount, int? ExecutionTimeMs,
    string OutputFormat, string Status, string? ErrorMessage, DateTime ExecutedAt,
    int TenantId = 0, string? TenantName = null);

public record GetExecutionLogsQuery(
    int PageIndex = 1, int PageSize = 20, int? TemplateId = null, string? Status = null,
    int? TenantId = null)
    : IRequest<ApiResponse<PagedResponse<ExecutionLogListItem>>>;

public class GetExecutionLogsHandler(IReportDbContext db, ICurrentTenant tenant, ICurrentUser user)
    : IRequestHandler<GetExecutionLogsQuery, ApiResponse<PagedResponse<ExecutionLogListItem>>>
{
    public async Task<ApiResponse<PagedResponse<ExecutionLogListItem>>> Handle(GetExecutionLogsQuery q, CancellationToken ct)
    {
        var isPlatformAdmin = user.Role == UserRole.SuperAdmin;

        // 超管可查看全部租户日志（可按 TenantId 过滤）；租户用户只能看本租户
        int? scopeTenant = isPlatformAdmin
            ? (q.TenantId is > 0 ? q.TenantId : null)
            : tenant.TenantId;

        if (!isPlatformAdmin && scopeTenant == null)
            return ApiResponse<PagedResponse<ExecutionLogListItem>>.Fail("需要租户上下文", "NO_TENANT");

        var total = await db.Db.Queryable<ReportExecutionLog>()
            .WhereIF(q.TemplateId.HasValue, l => l.TemplateId == q.TemplateId!.Value)
            .WhereIF(!string.IsNullOrEmpty(q.Status), l => l.Status.ToString() == q.Status)
            .WhereIF(scopeTenant.HasValue, l => l.TenantId == scopeTenant!.Value)
            .CountAsync();

        var logs = await db.Db.Queryable<ReportExecutionLog>()
            .WhereIF(q.TemplateId.HasValue, l => l.TemplateId == q.TemplateId!.Value)
            .WhereIF(!string.IsNullOrEmpty(q.Status), l => l.Status.ToString() == q.Status)
            .WhereIF(scopeTenant.HasValue, l => l.TenantId == scopeTenant!.Value)
            .OrderByDescending(l => l.ExecutedAt)
            .Skip((q.PageIndex - 1) * q.PageSize).Take(q.PageSize)
            .ToListAsync();

        var tplIds = logs.Select(l => l.TemplateId).Distinct().ToList();
        var tpls = tplIds.Count > 0
            ? await db.Db.Queryable<ReportTemplate>().Where(t => tplIds.Contains(t.Id)).ToListAsync()
            : new List<ReportTemplate>();
        var tplMap = tpls.ToDictionary(t => t.Id);

        var userIds = logs.Where(l => l.ExecutedBy.HasValue).Select(l => l.ExecutedBy!.Value).Distinct().ToList();
        var users = userIds.Count > 0
            ? await db.Db.Queryable<AppUser>().Where(u => userIds.Contains(u.Id)).ToListAsync()
            : new List<AppUser>();
        var userMap = users.ToDictionary(u => u.Id, u => u.DisplayName ?? u.Username);

        // 超管跨租户查看时需要展示租户名称
        Dictionary<int, string> tenantMap = new();
        if (isPlatformAdmin)
        {
            var tenants = await db.Db.Queryable<Domain.Entities.Tenant>().ToListAsync();
            tenantMap = tenants.ToDictionary(t => t.Id, t => t.Name);
        }

        var items = logs.Select(l =>
        {
            tplMap.TryGetValue(l.TemplateId, out var tpl);
            return new ExecutionLogListItem(
                l.Id, l.TemplateId, tpl?.Name, tpl?.Code,
                l.ExecutedBy,
                l.ExecutedBy.HasValue && userMap.TryGetValue(l.ExecutedBy.Value, out var n) ? n : null,
                l.RowCount, l.ExecutionTimeMs, l.OutputFormat, l.Status.ToString(),
                l.ErrorMessage, l.ExecutedAt,
                l.TenantId,
                tenantMap.TryGetValue(l.TenantId, out var tn) ? tn : null);
        }).ToList();

        return ApiResponse<PagedResponse<ExecutionLogListItem>>.Ok(
            new PagedResponse<ExecutionLogListItem>(items, total, q.PageIndex, q.PageSize,
                (int)Math.Ceiling((double)total / q.PageSize)), total);
    }
}
