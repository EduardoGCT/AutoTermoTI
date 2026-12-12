using AutoTermo.Api.Data;
using AutoTermo.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace AutoTermo.Api.Controllers;

[ApiController]
[Route("api/terms")]
public sealed class TermsController : ControllerBase
{
    private readonly SqliteDb _db;
    private readonly QueueService _queueService;

    public TermsController(SqliteDb db, QueueService queueService)
    {
        _db = db;
        _queueService = queueService;
    }

    [HttpGet("{id}/pdf")]
    public async Task<IActionResult> GetPdf(string id, CancellationToken ct = default)
    {
        var term = await _db.GetTermAsync(id, ct);
        if (term is null)
            return NotFound();

        if (string.IsNullOrWhiteSpace(term.PdfPath) || !System.IO.File.Exists(term.PdfPath))
            return NotFound(new { error = "PDF ainda não disponível neste ambiente (verifique o LibreOffice)." });

        Response.Headers.ContentDisposition = $"inline; filename=\"{Path.GetFileName(term.PdfPath)}\"";
        return PhysicalFile(term.PdfPath, "application/pdf");
    }

    [HttpGet("{id}/docx")]
    public async Task<IActionResult> GetDocx(string id, CancellationToken ct = default)
    {
        var term = await _db.GetTermAsync(id, ct);
        if (term is null || !System.IO.File.Exists(term.DocxPath))
            return NotFound();

        return PhysicalFile(
            term.DocxPath,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            Path.GetFileName(term.DocxPath));
    }

    [HttpPost("{id}/reprint")]
    public async Task<IActionResult> Reprint(string id, CancellationToken ct = default)
    {
        var job = await _queueService.RequeuePrintForTermAsync(id, ct);
        return job is null ? NotFound() : Ok(job);
    }
}
