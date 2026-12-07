using DynamicReport.Application.Commands.Ai;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

/// <summary>AI Provider 配置 + AI 生成报表模板</summary>
[ApiController]
[Route("api/ai")]
[Authorize]
public class AiController : ControllerBase
{
    private readonly IMediator _mediator;
    public AiController(IMediator mediator) => _mediator = mediator;

    // ---------- Provider ----------

    /// <summary>AI 配置列表</summary>
    [HttpGet("providers")]
    public async Task<IActionResult> List(CancellationToken ct)
        => Ok(await _mediator.Send(new GetAiProviderListQuery(), ct));

    /// <summary>AI 配置详情</summary>
    [HttpGet("providers/{id:int}")]
    public async Task<IActionResult> Detail(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetAiProviderDetailQuery(id), ct));

    /// <summary>新增/更新 AI 配置（id 为空则新增）</summary>
    [HttpPost("providers")]
    public async Task<IActionResult> Save([FromBody] SaveAiProviderCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    /// <summary>删除 AI 配置</summary>
    [HttpDelete("providers/{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new DeleteAiProviderCommand(id), ct));

    /// <summary>测试 AI 配置连通性</summary>
    [HttpPost("providers/test")]
    public async Task<IActionResult> Test([FromBody] TestAiProviderCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    /// <summary>获取服务商可用模型列表</summary>
    [HttpPost("providers/models")]
    public async Task<IActionResult> Models([FromBody] ListAiModelsCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    // ---------- 生成 ----------

    /// <summary>用 AI 根据自然语言描述生成报表 SQL</summary>
    [HttpPost("generate-template")]
    public async Task<IActionResult> Generate([FromBody] AiGenerateTemplateCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));
}
