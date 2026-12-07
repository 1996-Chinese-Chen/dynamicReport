namespace DynamicReport.Domain.Enums;

/// <summary>
/// 数据源元数据类型
/// </summary>
public enum MetadataType
{
    Table = 0,
    View = 1,
    Column = 2,
    Function = 3,
    Procedure = 4,
    BuiltinFunction = 5,
    BuiltinType = 6
}
