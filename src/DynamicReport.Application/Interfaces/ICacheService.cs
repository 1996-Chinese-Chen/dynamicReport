namespace DynamicReport.Application.Interfaces;

/// <summary>进程内缓存（元数据等低频变化数据）</summary>
public interface ICacheService
{
    T? Get<T>(string key) where T : class;
    void Set<T>(string key, T value, TimeSpan ttl) where T : class;
    void Remove(string key);
}
