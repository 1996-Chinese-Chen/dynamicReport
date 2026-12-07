namespace DynamicReport.Application.Commands.Schedule;

/// <summary>
/// 轻量 5 段 Cron 解析（分 时 日 月 周），支持 *、*/n、数字、逗号列表、a-b 范围。
/// 只用于报表定时任务，不引入额外依赖。
/// </summary>
public static class CronExpression
{
    public static bool TryNext(string cron, string? timeZone, DateTime afterUtc, out DateTime nextUtc)
    {
        nextUtc = default;
        var parts = (cron ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 5) return false;

        var tz = ResolveTimeZone(timeZone);
        var local = TimeZoneInfo.ConvertTimeFromUtc(afterUtc, tz);
        var start = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0).AddMinutes(1);

        // 最多找 366 天，覆盖年度任务
        for (var i = 0; i < 60 * 24 * 366; i++)
        {
            var t = start.AddMinutes(i);
            if (Match(parts[0], t.Minute, 0) &&
                Match(parts[1], t.Hour, 0) &&
                Match(parts[2], t.Day, 1) &&
                Match(parts[3], t.Month, 1) &&
                MatchWeek(parts[4], t))
            {
                nextUtc = TimeZoneInfo.ConvertTimeToUtc(t, tz);
                return true;
            }
        }
        return false;
    }

    /// <summary>校验 Cron 是否合法（能算出下次执行时间）</summary>
    public static bool Validate(string cron, string? timeZone)
        => TryNext(cron, timeZone, DateTime.UtcNow.AddYears(-2), out _);

    private static bool MatchWeek(string field, DateTime t)
    {
        if (field.Trim() == "*") return true;
        var dow = (int)t.DayOfWeek; // 0=周日
        return Match(field, dow, 0, allowSeven: true);
    }

    private static bool Match(string field, int value, int min, bool allowSeven = false)
    {
        foreach (var raw in field.Split(','))
        {
            var p = raw.Trim();
            if (p.Length == 0) continue;
            if (p == "*") return true;

            if (p.StartsWith("*/", StringComparison.Ordinal))
            {
                if (int.TryParse(p[2..], out var step) && step > 0 && (value - min) % step == 0)
                    return true;
                continue;
            }

            var dash = p.IndexOf('-');
            if (dash > 0)
            {
                if (int.TryParse(p[..dash], out var a) && int.TryParse(p[(dash + 1)..], out var b) &&
                    value >= a && value <= b)
                    return true;
                continue;
            }

            if (!int.TryParse(p, out var v)) continue;
            if (allowSeven && v == 7) v = 0;
            if (v == value) return true;
        }
        return false;
    }

    /// <summary>解析时区；Windows / Linux 时区名称不一致，找不到时回退到中国标准时间</summary>
    public static TimeZoneInfo ResolveTimeZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) id = "Asia/Shanghai";
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { /* Windows / Linux 名称差异 */ }

        try { return TimeZoneInfo.FindSystemTimeZoneById("China Standard Time"); }
        catch { return TimeZoneInfo.Utc; }
    }

    /// <summary>把 Cron 转成中文描述，列表页展示用</summary>
    public static string Describe(string cron)
    {
        var p = (cron ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 5) return cron ?? "";

        var (min, hour, day, month, week) = (p[0], p[1], p[2], p[3], p[4]);

        if (min.StartsWith("*/") && hour == "*" && day == "*" && month == "*" && week == "*")
            return $"每 {min[2..]} 分钟";

        if (hour.StartsWith("*/") && day == "*" && month == "*" && week == "*")
            return $"每 {hour[2..]} 小时";

        if (int.TryParse(min, out var m) && int.TryParse(hour, out var h))
        {
            if (day == "*" && month == "*" && week == "*")
                return $"每天 {h:00}:{m:00}";

            if (week != "*" && day == "*")
            {
                var names = new[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                var w = int.TryParse(week, out var wv) ? (wv == 7 ? 0 : wv) : -1;
                if (w >= 0 && w < 7) return $"每{names[w]} {h:00}:{m:00}";
            }

            if (day != "*" && week == "*" && int.TryParse(day, out var d))
                return $"每月 {d} 日 {h:00}:{m:00}";
        }

        return cron;
    }
}
