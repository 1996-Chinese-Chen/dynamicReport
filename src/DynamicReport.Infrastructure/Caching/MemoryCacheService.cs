using DynamicReport.Application.Interfaces;
using Microsoft.Extensions.Caching.Memory;

namespace DynamicReport.Infrastructure.Caching;

public sealed class MemoryCacheService(IMemoryCache cache) : ICacheService
{
    public T? Get<T>(string key) where T : class
        => cache.TryGetValue(key, out T? value) ? value : null;

    public void Set<T>(string key, T value, TimeSpan ttl) where T : class
        => cache.Set(key, value, ttl);

    public void Remove(string key) => cache.Remove(key);
}
