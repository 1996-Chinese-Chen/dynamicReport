using DynamicReport.Application.Commands.Tenant;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TenantsController : ControllerBase
{
    private readonly IMediator _mediator;
    public TenantsController(IMediator mediator) => _mediator = mediator;

    /// <summary>创建租户（SuperAdmin）</summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateTenantCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    /// <summary>租户列表（SuperAdmin）</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] GetTenantListQuery q, CancellationToken ct)
        => Ok(await _mediator.Send(q, ct));

    /// <summary>更新租户（SuperAdmin）</summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateTenantCommand cmd, CancellationToken ct)
    {
        cmd = cmd with { Id = id };
        return Ok(await _mediator.Send(cmd, ct));
    }

    /// <summary>启用/停用租户（SuperAdmin）</summary>
    [HttpPost("{id}/toggle")]
    public async Task<IActionResult> Toggle(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new ToggleTenantCommand(id), ct));
}
