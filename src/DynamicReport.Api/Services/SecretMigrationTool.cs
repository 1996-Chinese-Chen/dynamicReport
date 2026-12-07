using DynamicReport.Application.Interfaces;
using DynamicReport.Domain.Entities;
using DynamicReport.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace DynamicReport.Api.Services;

/// <summary>
/// 敏感配置迁移 / 主密钥轮换工具（命令行执行，执行前请先停掉 API 服务）。
///
/// 用法：
///   存量明文加密：  dotnet run -- --migrate-secrets --new-key &lt;新密钥base64&gt;
///   主密钥轮换：    dotnet run -- --migrate-secrets --old-key &lt;旧密钥&gt; --new-key &lt;新密钥&gt;
///   解密回滚：      dotnet run -- --migrate-secrets --old-key &lt;旧密钥&gt; --decrypt
///   只统计不写库：  追加 --dry-run
///
/// 覆盖字段：data_sources.connection_string / ai_providers.api_key / external_mcp_servers.auth_token
/// 特性：先完整预检再事务写入；重复执行安全（已是新密钥的行会自动跳过）。
/// </summary>
public static class SecretMigrationTool
{
    private enum ActionKind { None, Encrypt, Rotate, ToPlain }

    private sealed record PlanItem(string Label, string Sql, int Id, string NewValue);

    private sealed class Stat
    {
        public int Plaintext, Rotated, Decrypted, Skipped;
    }

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        string? Arg(string name)
        {
            for (var i = 0; i < args.Length - 1; i++)
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        var newKeyArg = Arg("--new-key");
        var oldKeyArg = Arg("--old-key");
        var dryRun = args.Any(a => a.Equals("--dry-run", StringComparison.OrdinalIgnoreCase));
        var decryptMode = args.Any(a => a.Equals("--decrypt", StringComparison.OrdinalIgnoreCase));

        if (decryptMode && string.IsNullOrWhiteSpace(oldKeyArg))
        {
            PrintUsage("解密回滚需要同时提供 --old-key");
            return 2;
        }
        if (!decryptMode && string.IsNullOrWhiteSpace(newKeyArg))
        {
            PrintUsage("缺少 --new-key");
            return 2;
        }

        SecretProtector? oldProtector = null, newProtector = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(oldKeyArg)) oldProtector = BuildProtector(oldKeyArg);
            if (!string.IsNullOrWhiteSpace(newKeyArg)) newProtector = BuildProtector(newKeyArg);
        }
        catch (Exception ex)
        {
            Console.WriteLine("[错误] " + ex.Message);
            return 2;
        }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IReportDbContext>();

        var plan = new List<PlanItem>();
        var errors = new List<string>();
        var stats = new Dictionary<string, Stat>();

        (ActionKind, string?, string?) Resolve(string label, int id, string value)
        {
            var encrypted = value.StartsWith(SecretProtector.Prefix, StringComparison.Ordinal);

            if (decryptMode)
            {
                if (!encrypted) return (ActionKind.None, null, null);
                try { return (ActionKind.ToPlain, oldProtector!.Decrypt(value), null); }
                catch { return (ActionKind.None, null, $"{label} id={id} 无法用 --old-key 解密"); }
            }

            if (!encrypted)
                return (ActionKind.Encrypt, newProtector!.Encrypt(value), null);

            // 密文：优先按旧密钥迁移；旧密钥解不开再看是否已经是新密钥（重复执行场景）
            if (oldProtector != null)
            {
                try
                {
                    var plain = oldProtector.Decrypt(value);
                    return (ActionKind.Rotate, newProtector!.Encrypt(plain), null);
                }
                catch
                {
                    // 继续尝试新密钥
                }
            }

            try
            {
                newProtector!.Decrypt(value);
                return (ActionKind.None, null, null);
            }
            catch
            {
                return (ActionKind.None, null,
                    $"{label} id={id} 无法用 --old-key / --new-key 解密，请确认旧密钥是否正确");
            }
        }

        async Task CollectAsync<T>(string label, string sql, Func<T, int> getId, Func<T, string?> getValue)
            where T : class, new()
        {
            var stat = stats.TryGetValue(label, out var s) ? s : stats[label] = new Stat();
            var rows = await db.Db.Queryable<T>().ToListAsync();
            foreach (var row in rows)
            {
                var id = getId(row);
                var value = getValue(row);
                if (string.IsNullOrWhiteSpace(value)) continue;

                var (kind, newValue, error) = Resolve(label, id, value);
                if (error != null) { errors.Add(error); continue; }

                switch (kind)
                {
                    case ActionKind.None: stat.Skipped++; break;
                    case ActionKind.Encrypt: stat.Plaintext++; plan.Add(new(label, sql, id, newValue!)); break;
                    case ActionKind.Rotate: stat.Rotated++; plan.Add(new(label, sql, id, newValue!)); break;
                    case ActionKind.ToPlain: stat.Decrypted++; plan.Add(new(label, sql, id, newValue!)); break;
                }
            }
        }

        Console.WriteLine("=== 敏感配置迁移 / 密钥轮换 ===");
        Console.WriteLine($"模式: {(decryptMode ? "解密回滚" : oldKeyArg != null ? "主密钥轮换" : "存量明文加密")}{(dryRun ? "（仅预检，不写库）" : "")}");
        Console.WriteLine();

        try
        {
            await CollectAsync<DataSource>("数据源连接串",
                "UPDATE data_sources SET connection_string = @value WHERE id = @id",
                x => x.Id, x => x.ConnectionString);
            await CollectAsync<AiProvider>("AI Key",
                "UPDATE ai_providers SET api_key = @value WHERE id = @id",
                x => x.Id, x => x.ApiKey);
            await CollectAsync<ExternalMcpServer>("外部 MCP Token",
                "UPDATE external_mcp_servers SET auth_token = @value WHERE id = @id",
                x => x.Id, x => x.AuthToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine("[错误] 读取数据库失败: " + ex.Message);
            return 1;
        }

        foreach (var (label, stat) in stats)
        {
            Console.WriteLine($"{label,-16} 待加密={stat.Plaintext}  待轮换={stat.Rotated}  待解密={stat.Decrypted}  已是最新={stat.Skipped}");
        }
        Console.WriteLine();

        if (errors.Count > 0)
        {
            Console.WriteLine($"[失败] 有 {errors.Count} 条记录无法处理，未写入任何数据：");
            foreach (var error in errors) Console.WriteLine("  - " + error);
            return 1;
        }

        if (plan.Count == 0)
        {
            Console.WriteLine("没有需要处理的记录。");
            return 0;
        }

        if (dryRun)
        {
            Console.WriteLine($"[预检] 共 {plan.Count} 条记录待更新，去掉 --dry-run 后执行写入。");
            return 0;
        }

        try
        {
            db.Db.Ado.BeginTran();
            foreach (var item in plan)
                await db.Db.Ado.ExecuteCommandAsync(item.Sql, new { value = item.NewValue, id = item.Id });
            db.Db.Ado.CommitTran();
        }
        catch (Exception ex)
        {
            db.Db.Ado.RollbackTran();
            Console.WriteLine("[失败] 写入出错，已回滚: " + ex.Message);
            return 1;
        }

        Console.WriteLine($"[完成] 已更新 {plan.Count} 条记录。请用同样的密钥配置启动服务。");
        return 0;
    }

    private static SecretProtector BuildProtector(string base64Key)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:EncryptionKey"] = base64Key.Trim()
            })
            .Build();
        return new SecretProtector(config, NullLogger<SecretProtector>.Instance);
    }

    private static void PrintUsage(string message)
    {
        Console.WriteLine("[用法错误] " + message);
        Console.WriteLine();
        Console.WriteLine("存量明文加密：dotnet run -- --migrate-secrets --new-key <base64 32字节>");
        Console.WriteLine("主密钥轮换：  dotnet run -- --migrate-secrets --old-key <旧> --new-key <新>");
        Console.WriteLine("解密回滚：    dotnet run -- --migrate-secrets --old-key <旧> --decrypt");
        Console.WriteLine("仅预检：      追加 --dry-run");
    }
}
