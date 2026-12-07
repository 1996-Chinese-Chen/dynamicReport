namespace DynamicReport.Application.Interfaces;

/// <summary>
/// 计数与限流存储：负责登录失败计数、接口限流、API Key 配额、分享访问次数。
/// 默认进程内存实现；配置 Redis 后自动切到 Redis，多实例共享同一份计数。
/// </summary>
public interface ICounterStore
{
    /// <summary>当前后端名称（memory / redis），用于启动日志</summary>
    string BackendName { get; }

    /// <summary>原子自增并返回最新值；key 不存在时从 initialValue 开始</summary>
    Task<long> IncrementAsync(string key, TimeSpan? ttl = null, long initialValue = 0);

    /// <summary>
    /// 原子“自增并判断上限”：未达上限返回自增后的值；已达上限返回 -1 且不自增。
    /// limit &lt;= 0 表示不限制。
    /// </summary>
    Task<long> TryIncrementAsync(string key, long limit, TimeSpan? ttl = null, long initialValue = 0);

    /// <summary>读取当前计数，不存在或已过期返回 0</summary>
    Task<long> GetAsync(string key);

    /// <summary>直接写入计数（可用于从数据库校正初始值）</summary>
    Task SetAsync(string key, long value, TimeSpan? ttl = null);

    /// <summary>删除计数</summary>
    Task RemoveAsync(string key);

    /// <summary>固定窗口限流：自增后判断是否未超过 limit</summary>
    Task<bool> TryAcquireAsync(string key, int limit, TimeSpan window);
}
