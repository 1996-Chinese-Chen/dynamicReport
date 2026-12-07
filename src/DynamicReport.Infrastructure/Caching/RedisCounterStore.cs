using DynamicReport.Application.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace DynamicReport.Infrastructure.Caching;

/// <summary>
/// Redis 计数器实现（多实例共享限流与配额）。
/// 所有自增/上限判断在 Lua 脚本里原子完成，避免并发下超发。
/// Redis 运行期异常时自动降级为进程内存，保证接口不被拖垮。
/// </summary>
public sealed class RedisCounterStore : ICounterStore
{
    // 自增：存在则保留较大值；ARGV[1]=初始值 ARGV[2]=TTL(毫秒, 0 表示不过期)
    private const string IncrScript = """
        local v = redis.call('GET', KEYS[1])
        if not v then
          redis.call('SET', KEYS[1], ARGV[1])
        elseif tonumber(v) < tonumber(ARGV[1]) then
          redis.call('SET', KEYS[1], ARGV[1])
        end
        local n = redis.call('INCR', KEYS[1])
        if tonumber(ARGV[2]) > 0 then redis.call('PEXPIRE', KEYS[1], ARGV[2]) end
        return n
        """;

    // 自增并判断上限：ARGV[1]=上限(<=0 不限制) ARGV[2]=TTL(毫秒) ARGV[3]=初始值
    private const string TryIncrScript = """
        local v = redis.call('GET', KEYS[1])
        if not v then
          redis.call('SET', KEYS[1], ARGV[3])
          v = ARGV[3]
        elseif tonumber(v) < tonumber(ARGV[3]) then
          redis.call('SET', KEYS[1], ARGV[3])
          v = ARGV[3]
        end
        if tonumber(ARGV[1]) > 0 and tonumber(v) >= tonumber(ARGV[1]) then
          return -1
        end
        local n = redis.call('INCR', KEYS[1])
        if tonumber(ARGV[2]) > 0 then redis.call('PEXPIRE', KEYS[1], ARGV[2]) end
        return n
        """;

    private readonly IDatabase _db;
    private readonly string _prefix;
    private readonly ILogger<RedisCounterStore> _logger;
    private readonly MemoryCounterStore _fallback = new();
    private DateTime _lastFallbackLog = DateTime.MinValue;

    public RedisCounterStore(IConnectionMultiplexer connection, string prefix, ILogger<RedisCounterStore> logger)
    {
        _db = connection.GetDatabase();
        _prefix = prefix;
        _logger = logger;
    }

    public string BackendName => "redis";

    public async Task<long> IncrementAsync(string key, TimeSpan? ttl = null, long initialValue = 0)
    {
        try
        {
            var result = await _db.ScriptEvaluateAsync(IncrScript,
                [Key(key)],
                [initialValue, ToMs(ttl)]);
            return (long)result;
        }
        catch (Exception ex)
        {
            LogFallback(ex);
            return await _fallback.IncrementAsync(key, ttl, initialValue);
        }
    }

    public async Task<long> TryIncrementAsync(string key, long limit, TimeSpan? ttl = null, long initialValue = 0)
    {
        try
        {
            var result = await _db.ScriptEvaluateAsync(TryIncrScript,
                [Key(key)],
                [limit, ToMs(ttl), initialValue]);
            return (long)result;
        }
        catch (Exception ex)
        {
            LogFallback(ex);
            return await _fallback.TryIncrementAsync(key, limit, ttl, initialValue);
        }
    }

    public async Task<long> GetAsync(string key)
    {
        try
        {
            var value = await _db.StringGetAsync(Key(key));
            return value.HasValue ? (long)value : 0;
        }
        catch (Exception ex)
        {
            LogFallback(ex);
            return await _fallback.GetAsync(key);
        }
    }

    public async Task SetAsync(string key, long value, TimeSpan? ttl = null)
    {
        try
        {
            await _db.StringSetAsync(Key(key), value,
                ttl.HasValue ? new Expiration(ttl.Value) : Expiration.Persist);
        }
        catch (Exception ex)
        {
            LogFallback(ex);
            await _fallback.SetAsync(key, value, ttl);
        }
    }

    public async Task RemoveAsync(string key)
    {
        try
        {
            await _db.KeyDeleteAsync(Key(key));
        }
        catch (Exception ex)
        {
            LogFallback(ex);
            await _fallback.RemoveAsync(key);
        }
    }

    public async Task<bool> TryAcquireAsync(string key, int limit, TimeSpan window)
    {
        var current = await IncrementAsync(key, window);
        return current <= limit;
    }

    private RedisKey Key(string key) => _prefix + key;

    private static long ToMs(TimeSpan? ttl) =>
        ttl.HasValue ? (long)ttl.Value.TotalMilliseconds : 0;

    private void LogFallback(Exception ex)
    {
        // 避免 Redis 故障时日志被刷爆
        if ((DateTime.UtcNow - _lastFallbackLog).TotalSeconds < 60) return;
        _lastFallbackLog = DateTime.UtcNow;
        _logger.LogWarning("Redis 计数操作失败，本次降级为进程内存计数：{Message}", ex.Message);
    }
}
