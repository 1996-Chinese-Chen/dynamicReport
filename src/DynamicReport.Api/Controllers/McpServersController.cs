using DynamicReport.Application.Commands.Ai;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

/// <summary>外部 MCP Server 配置</summary>
[ApiController]
[Route("api/mcp-servers")]
[Authorize]
public class McpServersController : ControllerBase
{
    private readonly IMediator _mediator;
    public McpServersController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
        => Ok(await _mediator.Send(new GetMcpServerListQuery(), ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Detail(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetMcpServerDetailQuery(id), ct));

    [HttpPost]
    public async Task<IActionResult> Save([FromBody] SaveMcpServerCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new DeleteMcpServerCommand(id), ct));
}
