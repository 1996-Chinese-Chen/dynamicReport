namespace DynamicReport.Domain.Enums;

/// <summary>
/// 报表输出类型
/// </summary>
public enum OutputType
{
    Table = 0,
    Chart = 1,
    Mixed = 2
}

/// <summary>
/// AI Provider 类型
/// </summary>
public enum AiProviderType
{
    OpenAi = 0,
    DeepSeek = 1,
    Ollama = 2,
    Custom = 3
}

/// <summary>
/// 执行状态
/// </summary>
public enum ExecutionStatus
{
    Success = 0,
    Failed = 1,
    Timeout = 2
}
