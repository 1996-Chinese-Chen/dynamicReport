using DynamicReport.Application.Commands.Report;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

/// <summary>公开的报表分享入口（无需登录，凭 token + 可选密码访问）</summary>
[ApiController]
[Route("api/share")]
[AllowAnonymous]
public class ShareController(IMediator mediator) : ControllerBase
{
    [HttpGet("{token}")]
    public async Task<IActionResult> Resolve(string token, [FromQuery] string? password, CancellationToken ct)
        => Ok(await mediator.Send(new ResolveShareQuery(token, password), ct));

    [HttpPost("{token}/run")]
    public async Task<IActionResult> Run(
        string token, [FromBody] ShareRunRequest? body, CancellationToken ct)
        => Ok(await mediator.Send(new RunShareQuery(
            token, body?.Password, body?.Format ?? "Json",
            body?.PageSize ?? 0, body?.PageIndex ?? 1), ct));
}

public record ShareRunRequest(
    string? Password, string? Format, int? PageSize, int? PageIndex);
