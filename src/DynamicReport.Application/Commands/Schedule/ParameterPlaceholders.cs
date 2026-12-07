using System.Globalization;
using System.Text.RegularExpressions;

namespace DynamicReport.Application.Commands.Schedule;

/// <summary>
/// 定时任务执行参数里的时间占位符，避免把日期写死。
/// 基础值：today / now / weekStart / weekEnd / monthStart / monthEnd / yearStart；
/// 可加偏移：{{today-7d}}、{{now-1h}}；
/// 可自定义格式：{{today:yyyyMMdd}}、{{now:yyyy-MM-dd HH:mm:ss}}。
/// 默认格式：monthEnd 与 now 带时分秒（monthEnd 为月末 23:59:59），其余为 yyyy-MM-dd。
/// </summary>
public static class ParameterPlaceholders
{
    private static readonly Regex Pattern = new(
        @"\{\{\s*(?<base>[A-Za-z]+)\s*(?:(?<sign>[+-])\s*(?<num>\d+)\s*(?<unit>[dwhmDWHM]))?\s*(?::\s*(?<fmt>[^}]+?))?\s*\}\}",
        RegexOptions.Compiled);

    /// <summary>把参数值里的占位符替换成时间文本，非字符串或没有占位符的值原样返回</summary>
    public static Dictionary<string, object?> ResolveAll(
        Dictionary<string, object?> parameters, TimeZoneInfo tz, DateTime? utcNow = null)
    {
        if (parameters.Count == 0) return parameters;

        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(utcNow ?? DateTime.UtcNow, tz);
        var result = new Dictionary<string, object?>(parameters.Count);
        foreach (var (key, value) in parameters)
            result[key] = value is string s && s.Contains("{{", StringComparison.Ordinal)
                ? Pattern.Replace(s, m => Format(m, nowLocal))
                : value;
        return result;
    }

    private static string Format(Match m, DateTime now)
    {
        var name = m.Groups["base"].Value.ToLowerInvariant();
        var date = name switch
        {
            "today" => now.Date,
            "now" or "datetime" => now,
            // 周一为一周开始
            "weekstart" => now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7)),
            "weekend" => now.Date.AddDays(6 - (((int)now.DayOfWeek + 6) % 7)),
            "monthstart" => new DateTime(now.Year, now.Month, 1),
            "monthend" => new DateTime(now.Year, now.Month, 1).AddMonths(1).AddSeconds(-1),
            "yearstart" => new DateTime(now.Year, 1, 1),
            _ => throw new FormatException(
                $"无法识别的时间占位符 {{{{{name}}}}}，可用：today、now、weekStart、weekEnd、monthStart、monthEnd、yearStart")
        };

        if (m.Groups["unit"].Success && int.TryParse(m.Groups["num"].Value, out var offset))
        {
            if (m.Groups["sign"].Value == "-") offset = -offset;
            date = m.Groups["unit"].Value.ToLowerInvariant() switch
            {
                "d" => date.AddDays(offset),
                "w" => date.AddDays(offset * 7),
                "h" => date.AddHours(offset),
                "m" => date.AddMinutes(offset),
                _ => date
            };
        }

        var fmt = m.Groups["fmt"].Success ? m.Groups["fmt"].Value.Trim() : null;
        if (string.IsNullOrWhiteSpace(fmt))
            // monthEnd 本身是月末 23:59:59，默认格式要保留时间，否则当区间上界会漏掉当天数据
            fmt = name is "now" or "datetime" or "monthend" ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd";

        return date.ToString(fmt, CultureInfo.InvariantCulture);
    }
}
