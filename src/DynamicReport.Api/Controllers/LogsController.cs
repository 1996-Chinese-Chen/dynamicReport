using DynamicReport.Application.Commands.Ai;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

/// <summary>报表执行日志</summary>
[ApiController]
[Route("api/logs")]
[Authorize]
public class LogsController : ControllerBase
{
    private readonly IMediator _mediator;
    public LogsController(IMediator mediator) => _mediator = mediator;

    [HttpGet("executions")]
    public async Task<IActionResult> Executions(
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? templateId = null,
        [FromQuery] string? status = null,
        [FromQuery] int? tenantId = null,
        CancellationToken ct = default)
        => Ok(await _mediator.Send(new GetExecutionLogsQuery(pageIndex, pageSize, templateId, status, tenantId), ct));
}
