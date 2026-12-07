using DynamicReport.Application.Commands.DataSource;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class DataSourcesController : ControllerBase
{
    private readonly IMediator _mediator;
    public DataSourcesController(IMediator mediator) => _mediator = mediator;

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateDataSourceCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateDataSourceCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd with { Id = id }, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new DeleteDataSourceCommand(id), ct));

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] GetDataSourceListQuery q, CancellationToken ct)
        => Ok(await _mediator.Send(q, ct));

    /// <summary>全部数据源（不分页，用于下拉框）</summary>
    [HttpGet("all")]
    public async Task<IActionResult> All(CancellationToken ct)
        => Ok(await _mediator.Send(new GetDataSourceListQuery(1, 500), ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Detail(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetDataSourceDetailQuery(id), ct));

    [HttpPost("test-connection")]
    public async Task<IActionResult> TestConnection([FromBody] TestConnectionCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    [HttpPost("{id:int}/refresh-metadata")]
    public async Task<IActionResult> RefreshMetadata(int id, CancellationToken ct)
        => Ok(await _mediator.Send(new RefreshMetadataCommand(id), ct));

    /// <summary>元数据树（表 + 字段），供 SQL 编辑器使用</summary>
    [HttpGet("{id:int}/metadata")]
    public async Task<IActionResult> Metadata(int id, [FromQuery] string? keyword, CancellationToken ct)
        => Ok(await _mediator.Send(new GetMetadataTreeQuery(id, keyword), ct));
}
