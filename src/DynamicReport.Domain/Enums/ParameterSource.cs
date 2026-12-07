namespace DynamicReport.Domain.Enums;

/// <summary>
/// 报表参数来源
/// </summary>
public enum ParameterSource
{
    /// <summary>外部传入（API 调用时传参）</summary>
    External = 0,
    
    /// <summary>固定值（忽略外部传入）</summary>
    Fixed = 1,
    
    /// <summary>从请求上下文提取（如 userId / tenantId）</summary>
    Context = 2
}
