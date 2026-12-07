using DynamicReport.Application.Commands.Schedule;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynamicReport.Api.Controllers;

/// <summary>定时报表任务（Cron + 邮件/飞书推送）</summary>
[ApiController]
[Route("api/schedules")]
[Authorize]
public class SchedulesController(IMediator mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await mediator.Send(new GetScheduleListQuery(), ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SaveScheduleCommand command, CancellationToken ct) =>
        Ok(await mediator.Send(command with { Id = null }, ct));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveScheduleCommand command, CancellationToken ct) =>
        Ok(await mediator.Send(command with { Id = id }, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        Ok(await mediator.Send(new DeleteScheduleCommand(id), ct));

    /// <summary>立即执行一次（同样会推送渠道），便于验证配置</summary>
    [HttpPost("{id:int}/run-now")]
    public async Task<IActionResult> RunNow(int id, CancellationToken ct) =>
        Ok(await mediator.Send(new RunScheduleNowCommand(id), ct));
}
