using DynamicReport.Application.Commands.Template;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TemplatesController : ControllerBase
{
    private readonly IMediator _mediator;
    public TemplatesController(IMediator mediator) => _mediator = mediator;

    [HttpPost]
    public async Task<IActionResult> Save([FromBody] SaveTemplateCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new DeleteTemplateCommand(id), ct));

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] GetTemplateListQuery q, CancellationToken ct)
        => Ok(await _mediator.Send(q, ct));

    [HttpGet("{id}")]
    public async Task<IActionResult> Detail(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetTemplateDetailQuery(id), ct));

    [HttpPost("preview-sql")]
    public async Task<IActionResult> PreviewSql([FromBody] PreviewSqlCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    // ================= 版本管理 =================

    [HttpGet("{id:int}/versions")]
    public async Task<IActionResult> Versions(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetTemplateVersionsQuery(id), ct));

    [HttpGet("versions/{versionId:int}")]
    public async Task<IActionResult> VersionDetail(int versionId, CancellationToken ct)
        => Ok(await _mediator.Send(new GetTemplateVersionQuery(versionId), ct));

    [HttpPost("{id:int}/rollback/{versionId:int}")]
    public async Task<IActionResult> Rollback(int id, int versionId, CancellationToken ct)
        => Ok(await _mediator.Send(new RollbackTemplateCommand(id, versionId), ct));

    // ================= 授权 =================

    [HttpGet("{id:int}/permissions")]
    public async Task<IActionResult> Permissions(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetTemplatePermissionsQuery(id), ct));

    [HttpPost("{id:int}/permissions")]
    public async Task<IActionResult> Grant(int id, [FromBody] GrantPermissionRequest body, CancellationToken ct)
        => Ok(await _mediator.Send(new GrantTemplatePermissionCommand(
            id, body.UserId, body.CanRun, body.CanExport), ct));

    [HttpDelete("{id:int}/permissions/{userId:int}")]
    public async Task<IActionResult> Revoke(int id, int userId, CancellationToken ct)
        => Ok(await _mediator.Send(new RevokeTemplatePermissionCommand(id, userId), ct));

    [HttpPut("{id:int}/public")]
    public async Task<IActionResult> SetPublic(int id, [FromBody] SetPublicRequest body, CancellationToken ct)
        => Ok(await _mediator.Send(new SetTemplatePublicCommand(id, body.IsPublic), ct));

    // ================= 参数动态选项 =================

    [HttpPost("{id:int}/parameter-options")]
    public async Task<IActionResult> ParameterOptions(
        int id, [FromBody] ParameterOptionsRequest body, CancellationToken ct)
        => Ok(await _mediator.Send(new GetParameterOptionsQuery(
            id, body.ParamName, body.Parameters), ct));
}

public record GrantPermissionRequest(int UserId, bool CanRun = true, bool CanExport = true);
public record SetPublicRequest(bool IsPublic);
public record ParameterOptionsRequest(
    string ParamName, Dictionary<string, object?>? Parameters = null);
