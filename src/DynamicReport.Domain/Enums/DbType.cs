namespace DynamicReport.Domain.Enums;

/// <summary>
/// 支持的数据库类型
/// </summary>
public enum DbType
{
    PostgreSql = 0,
    MySql = 1,
    SqlServer = 2,
    Oracle = 3,
    Sqlite = 4,
    Dm = 5,              // 达梦
    Kingbase = 6         // 人大金仓
}
