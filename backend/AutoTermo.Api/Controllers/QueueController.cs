using AutoTermo.Api.Data;
using AutoTermo.Api.Models;
using AutoTermo.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace AutoTermo.Api.Controllers;

[ApiController]
[Route("api/queue")]
public sealed class QueueController : ControllerBase
{
    private readonly SqliteDb _db;
    private readonly QueueService _queueService;

    public QueueController(SqliteDb db, QueueService queueService)
    {
        _db = db;
        _queueService = queueService;
    }

    [HttpGet]
    public async Task<ActionResult<QueueSummaryResponse>> List([FromQuery] string? scope = "today", CancellationToken ct = default)
    {
        var dateFilter = string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase)
            ? null
            : TimeHelper.TodayDateString();

        var tickets = await _db.ListTicketsAsync(dateFilter, ct);
        var pendingJobs = await _db.ListPrintJobsAsync(PrintJobStatus.Pending, limit: 200, ct: ct);

        return Ok(new QueueSummaryResponse
        {
            WaitingCount = tickets.Count(t => t.Status == QueueStatus.Aguardando),
            InServiceCount = tickets.Count(t => t.Status == QueueStatus.EmAtendimento),
            CompletedTodayCount = tickets.Count(t => t.Status == QueueStatus.Concluido),
            PendingPrintJobsCount = pendingJobs.Count,
            Tickets = tickets
        });
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<QueueTicket>> GetById(string id, CancellationToken ct = default)
    {
        var ticket = await _db.GetTicketAsync(id, ct);
        return ticket is null ? NotFound() : Ok(ticket);
    }

    [HttpPost]
    public async Task<ActionResult<QueueTicket>> Create([FromBody] CreateQueueTicketRequest request, CancellationToken ct = default)
    {
        try
        {
            var created = await _queueService.CreateTicketAsync(request, ct);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<QueueTicket>> Update(string id, [FromBody] UpdateQueueTicketRequest request, CancellationToken ct = default)
    {
        var updated = await _queueService.UpdateTicketAsync(id, request, ct);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPatch("{id}/status")]
    public async Task<ActionResult<QueueTicket>> UpdateStatus(string id, [FromBody] UpdateStatusRequest request, CancellationToken ct = default)
    {
        var updated = await _queueService.UpdateStatusAsync(id, request.Status, ct);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPost("call-next")]
    public async Task<ActionResult<QueueTicket>> CallNext(CancellationToken ct = default)
    {
        var today = TimeHelper.TodayDateString();
        var tickets = await _db.ListTicketsAsync(today, ct);
        var next = tickets
            .Where(t => t.Status == QueueStatus.Aguardando)
            .OrderBy(t => t.TicketNumber)
            .FirstOrDefault();

        if (next is null)
            return NoContent();

        var called = await _queueService.UpdateStatusAsync(next.Id, QueueStatus.EmAtendimento, ct);
        return Ok(called);
    }

    [HttpPost("{id}/terms")]
    public async Task<ActionResult<QueueTicket>> GenerateTerms(string id, [FromBody] GenerateTermsRequest request, CancellationToken ct = default)
    {
        try
        {
            var updated = await _queueService.GenerateTermsAsync(id, request, ct);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
