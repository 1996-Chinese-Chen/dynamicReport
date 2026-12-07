using System.Collections.Concurrent;
using DynamicReport.Application.Interfaces;

namespace DynamicReport.Infrastructure.Caching;

/// <summary>
/// 进程内计数器实现（单实例部署使用）。
/// 过期采用惰性清理 + 周期性扫描，避免 key 无限增长。
/// </summary>
public sealed class MemoryCounterStore : ICounterStore
{
    private sealed class Entry
    {
        public long Value;
        public DateTime ExpiresAt = DateTime.MaxValue;
    }

    private readonly ConcurrentDictionary<string, Entry> _map = new();
    private readonly object _gate = new();
    private long _ops;

    public string BackendName => "memory";

    public Task<long> IncrementAsync(string key, TimeSpan? ttl = null, long initialValue = 0)
    {
        lock (_gate)
        {
            var entry = GetEntry(key, initialValue);
            entry.Value++;
            entry.ExpiresAt = ExpireAt(ttl);
            SweepIfNeeded();
            return Task.FromResult(entry.Value);
        }
    }

    public Task<long> TryIncrementAsync(string key, long limit, TimeSpan? ttl = null, long initialValue = 0)
    {
        lock (_gate)
        {
            var entry = GetEntry(key, initialValue);
            if (limit > 0 && entry.Value >= limit)
                return Task.FromResult(-1L);

            entry.Value++;
            entry.ExpiresAt = ExpireAt(ttl);
            SweepIfNeeded();
            return Task.FromResult(entry.Value);
        }
    }

    public Task<long> GetAsync(string key)
    {
        lock (_gate)
        {
            if (!_map.TryGetValue(key, out var entry)) return Task.FromResult(0L);
            if (entry.ExpiresAt <= DateTime.UtcNow)
            {
                _map.TryRemove(key, out _);
                return Task.FromResult(0L);
            }
            return Task.FromResult(entry.Value);
        }
    }

    public Task SetAsync(string key, long value, TimeSpan? ttl = null)
    {
        lock (_gate)
        {
            var entry = _map.GetOrAdd(key, _ => new Entry());
            entry.Value = value;
            entry.ExpiresAt = ExpireAt(ttl);
        }
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key)
    {
        _map.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public async Task<bool> TryAcquireAsync(string key, int limit, TimeSpan window)
    {
        var current = await IncrementAsync(key, window);
        return current <= limit;
    }

    private Entry GetEntry(string key, long initialValue)
    {
        var now = DateTime.UtcNow;
        var entry = _map.GetOrAdd(key, _ => new Entry());
        if (entry.ExpiresAt <= now || entry.Value < initialValue)
        {
            // 已过期，或调用方给出更大的初始值（例如从数据库校正分享访问次数）
            entry.Value = initialValue;
        }
        return entry;
    }

    private static DateTime ExpireAt(TimeSpan? ttl) =>
        ttl.HasValue ? DateTime.UtcNow.Add(ttl.Value) : DateTime.MaxValue;

    private void SweepIfNeeded()
    {
        if (++_ops % 512 != 0) return;
        var now = DateTime.UtcNow;
        foreach (var kv in _map)
        {
            if (kv.Value.ExpiresAt <= now) _map.TryRemove(kv.Key, out _);
        }
    }
}
