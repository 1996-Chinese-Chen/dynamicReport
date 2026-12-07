namespace DynamicReport.Domain.Enums;

/// <summary>
/// 用户角色
/// </summary>
public enum UserRole
{
    /// <summary>平台超级管理员（tenant_id = NULL）</summary>
    SuperAdmin = 0,
    
    /// <summary>租户管理员</summary>
    TenantAdmin = 1,
    
    /// <summary>普通用户（可执行/编辑模板）</summary>
    User = 2,
    
    /// <summary>只读用户</summary>
    Viewer = 3
}
