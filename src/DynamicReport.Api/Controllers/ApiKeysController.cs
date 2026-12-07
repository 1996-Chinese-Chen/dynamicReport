using DynamicReport.Application.Commands.ApiKey;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

/// <summary>租户 API 密钥管理（登录用户使用，密钥只在创建时返回一次）</summary>
[ApiController]
[Route("api/api-keys")]
[Authorize]
public class ApiKeysController(IMediator mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await mediator.Send(new GetApiKeyListQuery(), ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateApiKeyCommand command, CancellationToken ct) =>
        Ok(await mediator.Send(command, ct));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateApiKeyCommand command, CancellationToken ct) =>
        Ok(await mediator.Send(command with { Id = id }, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        Ok(await mediator.Send(new DeleteApiKeyCommand(id), ct));

    /// <summary>密钥近 N 天调用量统计</summary>
    [HttpGet("{id:int}/usage")]
    public async Task<IActionResult> Usage(int id, [FromQuery] int days = 7, CancellationToken ct = default) =>
        Ok(await mediator.Send(new GetApiKeyUsageQuery(id, days), ct));
}
