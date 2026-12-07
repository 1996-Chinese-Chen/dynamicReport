using System.Text.Json;
using System.Text.RegularExpressions;

namespace DynamicReport.Application.Security;

/// <summary>
/// SQL 只读校验：模板 SQL、AI 生成 SQL、预览/执行前统一走这里，
/// 只允许单条 SELECT / WITH 查询，禁止任何增删改与 DDL 操作。
/// </summary>
public static class SqlGuard
{
    private static readonly string[] ForbiddenKeywords =
    {
        "INSERT", "UPDATE", "DELETE", "MERGE", "UPSERT",
        "CREATE", "ALTER", "DROP", "TRUNCATE", "RENAME",
        "GRANT", "REVOKE", "CALL", "EXEC", "EXECUTE", "DO",
        "COPY", "VACUUM", "CLUSTER", "REINDEX", "REFRESH",
        "INTO", "LOCK", "ATTACH", "DETACH", "PRAGMA"
    };

    /// <summary>校验 SQL 是否只读；通过返回 null，否则返回错误提示</summary>
    public static string? Validate(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql)) return "SQL 不能为空";

        var cleaned = StripLiteralsAndComments(sql);
        var trimmed = cleaned.Trim().TrimEnd(';').Trim();
        if (trimmed.Length == 0) return "SQL 不能为空";

        if (trimmed.Contains(';'))
            return "只允许单条查询语句，不能包含多条 SQL（分号分隔）";

        var normalized = Regex.Replace(trimmed, @"\s+", " ");
        var isQuery = Regex.IsMatch(normalized, @"^(SELECT|WITH)\b", RegexOptions.IgnoreCase)
                      || Regex.IsMatch(normalized, @"^\(\s*SELECT\b", RegexOptions.IgnoreCase);
        if (!isQuery)
            return "只允许执行查询语句（必须以 SELECT 或 WITH 开头）";

        foreach (var keyword in ForbiddenKeywords)
        {
            if (Regex.IsMatch(normalized, $@"\b{keyword}\b", RegexOptions.IgnoreCase))
                return $"SQL 中不允许包含 {keyword} 操作，报表只能执行只读查询";
        }

        return null;
    }

    /// <summary>校验多 Sheet 配置里每个 Sheet 的独立 SQL</summary>
    public static string? ValidateSheetConfigs(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("sheets", out var sheets) ||
                sheets.ValueKind != JsonValueKind.Array)
                return null;

            foreach (var sheet in sheets.EnumerateArray())
            {
                if (!sheet.TryGetProperty("sql", out var sqlEl) || sqlEl.ValueKind != JsonValueKind.String)
                    continue;
                var name = sheet.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? nameEl.GetString()
                    : null;
                var error = Validate(sqlEl.GetString());
                if (error != null)
                    return string.IsNullOrWhiteSpace(name) ? error : $"Sheet「{name}」的 SQL：{error}";
            }
        }
        catch
        {
            // 配置不是合法 JSON 时交给后续流程处理
        }
        return null;
    }

    /// <summary>去掉注释与字符串/引号标识符，避免把字面量里的关键字误判为操作</summary>
    private static string StripLiteralsAndComments(string sql)
    {
        var s = Regex.Replace(sql, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        s = Regex.Replace(s, @"--[^\r\n]*", " ");
        s = Regex.Replace(s, @"\$([A-Za-z_]\w*)?\$.*?\$\1\$", " ", RegexOptions.Singleline);
        s = Regex.Replace(s, @"'(?:[^']|'')*'", "''");
        s = Regex.Replace(s, @"""(?:[^""]|"""")*""", @"""""");
        s = Regex.Replace(s, @"`(?:[^`]|``)*`", "``");
        s = Regex.Replace(s, @"\[(?:[^\]]|\]\])*\]", "[]");
        return s;
    }
}
