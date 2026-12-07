namespace DynamicReport.Application.Options;

/// <summary>
/// 登录安全策略（appsettings 的 Security 段，未配置时使用默认值）。
/// </summary>
public sealed class LoginSecurityOptions
{
    /// <summary>同一邮箱连续登录失败多少次后锁定，默认 5 次</summary>
    public int MaxFailures { get; init; } = 5;

    /// <summary>锁定时长（分钟），也是失败计数的滑动过期时间，默认 5 分钟</summary>
    public int LockMinutes { get; init; } = 5;
}
