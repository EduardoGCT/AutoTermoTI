using AutoTermo.Api.Data;
using AutoTermo.Api.Hubs;
using AutoTermo.Api.Models;
using AutoTermo.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace AutoTermo.Api.Controllers;

[ApiController]
[Route("api/print-jobs")]
public sealed class PrintJobsController : ControllerBase
{
    private readonly SqliteDb _db;
    private readonly PrintDispatcherService _printDispatcher;
    private readonly IHubContext<QueueHub> _hub;

    public PrintJobsController(SqliteDb db, PrintDispatcherService printDispatcher, IHubContext<QueueHub> hub)
    {
        _db = db;
        _printDispatcher = printDispatcher;
        _hub = hub;
    }

    [HttpGet]
    public async Task<ActionResult<List<PrintJob>>> List([FromQuery] PrintJobStatus? status = null, [FromQuery] int limit = 50, CancellationToken ct = default)
    {
        var jobs = await _db.ListPrintJobsAsync(status, limit: Math.Clamp(limit, 1, 200), ct: ct);
        return Ok(jobs);
    }

    [HttpPost("claim-next")]
    public async Task<ActionResult<PrintJob>> ClaimNext([FromQuery] string mode = "windows-agent", CancellationToken ct = default)
    {
        var job = await _db.ClaimNextPendingPrintJobAsync(mode, ct);
        if (job is null)
            return NoContent();

        await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);
        return Ok(job);
    }

    [HttpPost("{id}/complete")]
    public async Task<ActionResult<PrintJob>> Complete(string id, CancellationToken ct = default)
    {
        var job = await _db.GetPrintJobAsync(id, ct);
        if (job is null)
            return NotFound();

        job.Status = PrintJobStatus.Printed;
        job.PrintedAt = TimeHelper.NowBrazil();
        job.ErrorMessage = null;
        await _db.UpdatePrintJobAsync(job, ct);

        await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);
        await _hub.Clients.All.SendAsync("QueueUpdated", ct);
        await _hub.Clients.Group($"ticket:{job.TicketId}").SendAsync("TicketUpdated", job.TicketId, ct);
        return Ok(job);
    }

    [HttpPost("{id}/fail")]
    public async Task<ActionResult<PrintJob>> Fail(string id, [FromBody] PrintJobFailRequest request, CancellationToken ct = default)
    {
        var job = await _db.GetPrintJobAsync(id, ct);
        if (job is null)
            return NotFound();

        job.Status = PrintJobStatus.Failed;
        job.ErrorMessage = string.IsNullOrWhiteSpace(request.ErrorMessage) ? "Erro desconhecido na impressão." : request.ErrorMessage.Trim();
        await _db.UpdatePrintJobAsync(job, ct);

        await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);
        await _hub.Clients.All.SendAsync("QueueUpdated", ct);
        return Ok(job);
    }

    [HttpPost("{id}/retry")]
    public async Task<ActionResult<PrintJob>> Retry(string id, CancellationToken ct = default)
    {
        var existing = await _db.GetPrintJobAsync(id, ct);
        if (existing is null)
            return NotFound();

        var settings = await _db.GetSettingsAsync(ct);
        var mode = settings.PrintMode == "cups" ? "cups" : "windows-agent";

        var updated = existing with
        {
            Status = PrintJobStatus.Pending,
            TargetMode = mode,
            ErrorMessage = null,
            PrintedAt = null
        };
        await _db.UpdatePrintJobAsync(updated, ct);

        if (mode == "cups")
            _printDispatcher.NotifyNewJob();

        await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);
        await _hub.Clients.All.SendAsync("QueueUpdated", ct);
        return Ok(updated);
    }
}
