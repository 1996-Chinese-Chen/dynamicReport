using System.Net;
using System.Net.Mail;
using System.Text.Json;
using DynamicReport.Application.Commands.Report;
using DynamicReport.Application.Commands.Schedule;
using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Domain.Enums;
using DynamicReport.Infrastructure.Security;
using MediatR;

namespace DynamicReport.Api.Services;

/// <summary>
/// 执行一条定时任务：按模板生成报表文件，再按配置的渠道推送（邮件附件 / 飞书文本 + 下载链接）。
/// </summary>
public sealed class ScheduleRunner(
    IReportDbContext db,
    IMediator mediator,
    ICurrentTenant tenant,
    ICurrentUser user,
    IDownloadTokenService downloadTokens,
    IConfiguration configuration,
    IHttpClientFactory httpFactory,
    ILogger<ScheduleRunner> logger) : IScheduleRunner
{
    public async Task<(bool Ok, string Message, string? DownloadUrl)> RunAsync(int scheduleId, CancellationToken ct)
    {
        var schedule = await db.Db.Queryable<ReportSchedule>().FirstAsync(s => s.Id == scheduleId);
        if (schedule == null) return (false, "定时任务不存在", null);

        var ctx = tenant as CurrentContext;
        if (ctx == null) return (false, "当前上下文不支持设置租户，无法执行定时任务", null);

        var tpl = await db.Db.Queryable<ReportTemplate>()
            .FirstAsync(t => t.Id == schedule.TemplateId && t.TenantId == schedule.TenantId);
        if (tpl == null) return (false, "报表模板已被删除", null);

        // 后台执行没有 HTTP 请求，需要手动补齐租户与操作人上下文
        ctx.TenantId = schedule.TenantId;
        ctx.TenantCode = tpl.TenantId.ToString();
        ctx.TenantName = ctx.TenantName ?? "";
        ctx.Role = UserRole.TenantAdmin;
        ctx.Id = schedule.CreatedBy ?? 0;
        ctx.Username = "scheduler";
        ctx.DisplayName = "定时任务";

        var tz = CronExpression.ResolveTimeZone(schedule.TimeZone);

        var format = schedule.Format switch
        {
            "csv" => "Csv",
            "json" => "Json",
            _ => "Excel"
        };

        await db.Db.Ado.ExecuteCommandAsync(
            "update report_schedules set last_status = 'running', updated_at = @now where id = @id",
            new { now = DateTime.UtcNow, id = schedule.Id });

        try
        {
            // 参数值里允许写 {{today}} / {{today-7d}} 这类占位符，执行前按任务时区替换成实际时间
            var parameters = ParameterPlaceholders.ResolveAll(
                ParseParameters(schedule.ParametersJson), tz);

            var result = await mediator.Send(new ExecuteReportCommand(
                null, schedule.TemplateId, parameters, 0, 1, format), ct);

            if (!result.Success)
                return await Fail(schedule, result.Message ?? "报表执行失败", ct);

            var downloadUrl = result.Data?.DownloadUrl;
            var fileName = string.IsNullOrWhiteSpace(downloadUrl) ? null : Path.GetFileName(downloadUrl);
            string? signedUrl = null;

            var linkMinutes = 0;
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                // 推送出去的链接会被收件人隔一段时间才点开，有效期单独放宽（默认 24 小时）
                linkMinutes = Math.Clamp(
                    configuration.GetValue<int?>("App:ScheduleLinkMinutes")
                    ?? configuration.GetValue<int?>("ApiKey:DownloadUrlMinutes") ?? 1440, 1, 10080);
                var expires = DateTimeOffset.UtcNow.AddMinutes(linkMinutes);
                var token = downloadTokens.CreateToken(fileName, expires);
                var baseUrl = (configuration["App:PublicBaseUrl"] ?? "http://localhost:5000").TrimEnd('/');
                signedUrl = $"{baseUrl}/api/reports/download/{Uri.EscapeDataString(fileName)}?token={Uri.EscapeDataString(token)}";
            }

            var sentAt = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
            var text = $"【定时报表】{schedule.Name}\n模板：{tpl.Name}\n生成时间：{sentAt:yyyy-MM-dd HH:mm:ss}"
                       + (signedUrl == null ? "" : $"\n下载（{LinkValidity(linkMinutes)}内有效）：{signedUrl}");

            var channels = ParseChannels(schedule.ChannelsJson);
            var sent = 0;
            foreach (var ch in channels)
            {
                switch (ch.Type)
                {
                    case "email":
                        await SendEmailAsync(ch.To ?? new List<string>(), schedule.Name, text, fileName, ct);
                        break;
                    case "feishu":
                        await SendFeishuAsync(ch.Webhook!, ch.Secret, text, ct);
                        break;
                    case "dingtalk":
                        await SendDingTalkAsync(ch.Webhook!, ch.Secret, text, ct);
                        break;
                    case "feishuApp":
                        await SendFeishuAppAsync(ch, text, fileName, ct);
                        break;
                    default:
                        continue;
                }
                sent++;
            }

            await db.Db.Ado.ExecuteCommandAsync(
                """
                update report_schedules
                set last_status = 'success', last_error = null, last_run_at = @now, updated_at = @now
                where id = @id
                """,
                new { now = DateTime.UtcNow, id = schedule.Id });

            var message = sent == 0
                ? "报表已生成（未配置推送渠道）"
                : $"报表已生成并推送到 {sent} 个渠道";
            return (true, message, signedUrl);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "定时任务 {Id} 执行失败", schedule.Id);
            return await Fail(schedule, ex.Message, ct);
        }
    }

    private async Task<(bool, string, string?)> Fail(ReportSchedule schedule, string message, CancellationToken ct)
    {
        try
        {
            await db.Db.Ado.ExecuteCommandAsync(
                """
                update report_schedules
                set last_status = 'failed', last_error = @err, last_run_at = @now, updated_at = @now
                where id = @id
                """,
                new { err = message.Length > 1000 ? message[..1000] : message, now = DateTime.UtcNow, id = schedule.Id });
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "更新定时任务失败状态出错");
        }
        return (false, message, null);
    }

    private async Task SendEmailAsync(
        List<string> to, string subject, string body, string? fileName, CancellationToken ct)
    {
        var host = configuration["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
            throw new InvalidOperationException("未配置邮件服务器：请在 appsettings 里设置 Smtp:Host / Port / User / Password / From");
        if (to.Count == 0)
            throw new InvalidOperationException("邮件渠道没有填写收件人");

        using var client = new SmtpClient(host, configuration.GetValue<int?>("Smtp:Port") ?? 587)
        {
            EnableSsl = configuration.GetValue<bool?>("Smtp:EnableSsl") ?? true
        };
        var smtpUser = configuration["Smtp:User"];
        if (!string.IsNullOrWhiteSpace(smtpUser))
            client.Credentials = new NetworkCredential(smtpUser, configuration["Smtp:Password"]);

        using var message = new MailMessage
        {
            From = new MailAddress(configuration["Smtp:From"] ?? smtpUser ?? "noreply@localhost"),
            Subject = subject,
            Body = body
        };
        foreach (var addr in to.Where(a => !string.IsNullOrWhiteSpace(a)))
            message.To.Add(addr.Trim());

        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "exports", Path.GetFileName(fileName));
            if (System.IO.File.Exists(path)) message.Attachments.Add(new Attachment(path));
        }

        await client.SendMailAsync(message, ct);
    }

    private async Task SendFeishuAsync(string webhook, string? secret, string text, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(webhook))
            throw new InvalidOperationException("飞书渠道没有填写 Webhook 地址");

        var http = httpFactory.CreateClient("notify");
        object payload = new { msg_type = "text", content = new { text } };

        // 群机器人开启「签名校验」后必须带 timestamp + sign
        if (!string.IsNullOrWhiteSpace(secret))
        {
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            payload = new
            {
                timestamp = ts,
                sign = FeishuSign(ts, secret!),
                msg_type = "text",
                content = new { text }
            };
        }

        var resp = await http.PostAsJsonAsync(webhook, payload, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"飞书推送失败：HTTP {(int)resp.StatusCode} {body}");

        // 飞书业务错误也是 HTTP 200，需要看 code
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("code", out var code) &&
                code.TryGetInt32(out var c) && c != 0)
                throw new InvalidOperationException($"飞书推送失败：{body}");
        }
        catch (JsonException) { /* 非 JSON 响应忽略 */ }
    }

    private async Task SendDingTalkAsync(string webhook, string? secret, string text, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(webhook))
            throw new InvalidOperationException("钉钉渠道没有填写 Webhook 地址");

        var url = webhook;
        if (!string.IsNullOrWhiteSpace(secret))
        {
            var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var sign = DingTalkSign(ts, secret!);
            url += (url.Contains('?') ? "&" : "?") +
                   $"timestamp={ts}&sign={Uri.EscapeDataString(sign)}";
        }

        var http = httpFactory.CreateClient("notify");
        var resp = await http.PostAsJsonAsync(url, new
        {
            msgtype = "text",
            text = new { content = text }
        }, ct);

        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"钉钉推送失败：HTTP {(int)resp.StatusCode} {body}");

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errcode", out var code) &&
                code.TryGetInt32(out var c) && c != 0)
                throw new InvalidOperationException($"钉钉推送失败：{body}");
        }
        catch (JsonException) { /* 非 JSON 响应忽略 */ }
    }

    /// <summary>
    /// 飞书自建应用机器人：用 App ID / App Secret 换 tenant_access_token，再调 im/v1/messages 发到指定群。
    /// 有报表文件时先上传文件直接发附件，上传失败则退回文本 + 下载链接。
    /// </summary>
    private async Task SendFeishuAppAsync(Channel ch, string text, string? fileName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ch.AppId) || string.IsNullOrWhiteSpace(ch.Secret))
            throw new InvalidOperationException("飞书自建应用渠道缺少 App ID 或 App Secret");
        if (string.IsNullOrWhiteSpace(ch.ChatId))
            throw new InvalidOperationException("飞书自建应用渠道缺少群 chat_id");

        var http = httpFactory.CreateClient("notify");
        var apiBase = (configuration["Feishu:ApiBase"] ?? "https://open.feishu.cn").TrimEnd('/');
        var token = await GetFeishuTenantTokenAsync(http, apiBase, ch.AppId!, ch.Secret!, ct);

        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var filePath = Path.Combine(Directory.GetCurrentDirectory(), "exports", Path.GetFileName(fileName));
            if (System.IO.File.Exists(filePath))
            {
                var fileKey = await UploadFeishuFileAsync(http, apiBase, token, filePath, ct);
                if (!string.IsNullOrWhiteSpace(fileKey))
                {
                    await PostFeishuMessageAsync(http, apiBase, token, ch.ChatId!, "file",
                        JsonSerializer.Serialize(new { file_key = fileKey }), ct);
                    return;
                }
            }
        }

        await PostFeishuMessageAsync(http, apiBase, token, ch.ChatId!, "text",
            JsonSerializer.Serialize(new { text }), ct);
    }

    private async Task<string> GetFeishuTenantTokenAsync(
        HttpClient http, string apiBase, string appId, string appSecret, CancellationToken ct)
    {
        var resp = await http.PostAsJsonAsync($"{apiBase}/open-apis/auth/v3/tenant_access_token/internal",
            new { app_id = appId, app_secret = appSecret }, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("code", out var code) && code.TryGetInt32(out var c) && c != 0)
            throw new InvalidOperationException($"飞书应用换取 token 失败：{body}");
        var token = doc.RootElement.TryGetProperty("tenant_access_token", out var t) ? t.GetString() : null;
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException($"飞书应用换取 token 失败：{body}");
        return token!;
    }

    private async Task<string?> UploadFeishuFileAsync(
        HttpClient http, string apiBase, string token, string filePath, CancellationToken ct)
    {
        try
        {
            using var content = new MultipartFormDataContent();
            content.Add(new StringContent("stream"), "file_type");
            content.Add(new StringContent(Path.GetFileName(filePath)), "file_name");
            var bytes = await System.IO.File.ReadAllBytesAsync(filePath, ct);
            var fileContent = new ByteArrayContent(bytes);
            fileContent.Headers.ContentType =
                new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            content.Add(fileContent, "file", Path.GetFileName(filePath));

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{apiBase}/open-apis/im/v1/files")
            { Content = content };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            var resp = await http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("code", out var code) && code.TryGetInt32(out var c) && c != 0)
            {
                logger.LogWarning("飞书文件上传失败，改为发送文本链接：{Body}", body);
                return null;
            }
            return doc.RootElement.TryGetProperty("data", out var data) &&
                   data.TryGetProperty("file_key", out var key) ? key.GetString() : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "飞书文件上传失败，改为发送文本链接");
            return null;
        }
    }

    private static async Task PostFeishuMessageAsync(
        HttpClient http, string apiBase, string token, string chatId, string msgType, string content,
        CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post,
            $"{apiBase}/open-apis/im/v1/messages?receive_id_type=chat_id");
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(
            JsonSerializer.Serialize(new { receive_id = chatId, msg_type = msgType, content }),
            System.Text.Encoding.UTF8, "application/json");

        var resp = await http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"飞书推送失败：HTTP {(int)resp.StatusCode} {body}");

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("code", out var code) && code.TryGetInt32(out var c) && c != 0)
            throw new InvalidOperationException($"飞书推送失败：{body}");
    }

    private static string LinkValidity(int minutes) =>
        minutes % 1440 == 0 ? $"{minutes / 1440} 天" : minutes >= 60 ? $"{minutes / 60} 小时" : $"{minutes} 分钟";

    /// <summary>飞书签名：key = timestamp + "\n" + secret，消息为空串</summary>
    private static string FeishuSign(string timestamp, string secret)
    {
        using var hmac = new System.Security.Cryptography.HMACSHA256(
            System.Text.Encoding.UTF8.GetBytes(timestamp + "\n" + secret));
        return Convert.ToBase64String(hmac.ComputeHash(Array.Empty<byte>()));
    }

    /// <summary>钉钉签名：key = secret，消息为 timestamp + "\n" + secret</summary>
    private static string DingTalkSign(string timestamp, string secret)
    {
        using var hmac = new System.Security.Cryptography.HMACSHA256(
            System.Text.Encoding.UTF8.GetBytes(secret));
        var data = System.Text.Encoding.UTF8.GetBytes(timestamp + "\n" + secret);
        return Convert.ToBase64String(hmac.ComputeHash(data));
    }

    private static Dictionary<string, object?> ParseParameters(string? json)
    {
        var result = new Dictionary<string, object?>();
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var p in doc.RootElement.EnumerateObject())
                result[p.Name] = ToClr(p.Value);
        }
        catch { /* 参数非法时按无参执行，由 SQL 层给出提示 */ }
        return result;
    }

    private static object? ToClr(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.TryGetInt64(out var l) ? l : e.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        _ => e.GetRawText()
    };

    private static List<Channel> ParseChannels(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<Channel>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return new List<Channel>();

            var list = new List<Channel>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var type = item.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (type == "email")
                {
                    var to = new List<string>();
                    if (item.TryGetProperty("to", out var arr) && arr.ValueKind == JsonValueKind.Array)
                        to.AddRange(arr.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0));
                    if (to.Count > 0) list.Add(new Channel("email", To: to));
                }
                else if (type == "feishu" || type == "dingtalk")
                {
                    var webhook = item.TryGetProperty("webhook", out var w) ? w.GetString() : null;
                    var secret = item.TryGetProperty("secret", out var s) ? s.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(webhook))
                        list.Add(new Channel(type!, webhook!, string.IsNullOrWhiteSpace(secret) ? null : secret));
                }
                else if (type == "feishuApp")
                {
                    var appId = item.TryGetProperty("appId", out var a) ? a.GetString() : null;
                    var appSecret = item.TryGetProperty("appSecret", out var sc) ? sc.GetString() : null;
                    var chatId = item.TryGetProperty("chatId", out var cid) ? cid.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(appId) && !string.IsNullOrWhiteSpace(appSecret) &&
                        !string.IsNullOrWhiteSpace(chatId))
                        list.Add(new Channel("feishuApp", Secret: appSecret, AppId: appId, ChatId: chatId));
                }
            }
            return list;
        }
        catch { return new List<Channel>(); }
    }

    private sealed record Channel(
        string Type,
        string? Webhook = null,
        string? Secret = null,
        List<string>? To = null,
        string? AppId = null,
        string? ChatId = null);
}
