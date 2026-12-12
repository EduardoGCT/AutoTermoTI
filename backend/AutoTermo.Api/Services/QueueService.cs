using AutoTermo.Api.Data;
using AutoTermo.Api.Hubs;
using AutoTermo.Api.Models;
using Microsoft.AspNetCore.SignalR;

namespace AutoTermo.Api.Services;

public sealed class QueueService
{
    private readonly SqliteDb _db;
    private readonly TermTemplateService _templateService;
    private readonly PrintDispatcherService _printDispatcher;
    private readonly IHubContext<QueueHub> _hub;

    public QueueService(
        SqliteDb db,
        TermTemplateService templateService,
        PrintDispatcherService printDispatcher,
        IHubContext<QueueHub> hub)
    {
        _db = db;
        _templateService = templateService;
        _printDispatcher = printDispatcher;
        _hub = hub;
    }

    public async Task<QueueTicket> CreateTicketAsync(CreateQueueTicketRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.EmployeeName))
            throw new ArgumentException("Nome do colaborador é obrigatório.");
        if (string.IsNullOrWhiteSpace(request.Role))
            throw new ArgumentException("Cargo é obrigatório.");

        var settings = await _db.GetSettingsAsync(ct);
        var now = TimeHelper.NowBrazil();
        var today = TimeHelper.TodayDateString();

        var equipment = NormalizeEquipment(request.Equipment, settings);
        var ticketDraft = new QueueTicket
        {
            Id = Guid.NewGuid().ToString("N"),
            TicketDate = today,
            CreatedAt = now,
            UpdatedAt = now,
            Reason = request.Reason,
            Status = QueueStatus.Aguardando,
            EmployeeName = request.EmployeeName.Trim(),
            Role = request.Role.Trim(),
            Project = string.IsNullOrWhiteSpace(request.Project) ? settings.DefaultProject : request.Project.Trim(),
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            PrimaryEquipment = equipment,
            ReturnedEquipment = request.Reason == VisitReason.Devolucao ? equipment : null
        };

        var inserted = await _db.InsertTicketAsync(ticketDraft, ct);

        // Determine automatic term generation based on visit reason:
        // - Admissao -> Termo de Responsabilidade
        // - Devolucao -> Termo de Devolucao
        // - Manutencao -> Enters queue with basic info; TI decides on site whether to generate 0, 1 or 2 terms.
        var initialTerms = request.Reason switch
        {
            VisitReason.Admissao => new List<TermType> { TermType.Responsabilidade },
            VisitReason.Devolucao => new List<TermType> { TermType.Devolucao },
            _ => new List<TermType>()
        };

        if (initialTerms.Count > 0)
        {
            var hasSerialOrAsset = !string.IsNullOrWhiteSpace(equipment.NumeroSerie) ||
                                   !string.IsNullOrWhiteSpace(equipment.Patrimonio);
            var shouldPrint = settings.AutoPrintOnSubmit &&
                              settings.PrintMode != "manual" &&
                              (!settings.RequireSerialOrAssetForAutoPrint || hasSerialOrAsset);

            await GenerateTermsInternalAsync(inserted, initialTerms, shouldPrint, settings, ct);
        }

        var fullTicket = await _db.GetTicketAsync(inserted.Id, ct) ?? inserted;
        await BroadcastQueueChangesAsync(fullTicket.Id, ct);
        return fullTicket;
    }

    public async Task<QueueTicket?> UpdateTicketAsync(string id, UpdateQueueTicketRequest request, CancellationToken ct = default)
    {
        var existing = await _db.GetTicketAsync(id, ct);
        if (existing is null)
            return null;

        ApplyUpdates(existing, request);
        existing.UpdatedAt = TimeHelper.NowBrazil();
        await _db.UpdateTicketAsync(existing, ct);

        var updated = await _db.GetTicketAsync(id, ct) ?? existing;
        await BroadcastQueueChangesAsync(updated.Id, ct);
        return updated;
    }

    public async Task<QueueTicket?> UpdateStatusAsync(string id, QueueStatus newStatus, CancellationToken ct = default)
    {
        var existing = await _db.GetTicketAsync(id, ct);
        if (existing is null)
            return null;

        var now = TimeHelper.NowBrazil();
        existing.Status = newStatus;
        existing.UpdatedAt = now;

        if (newStatus == QueueStatus.EmAtendimento && existing.CalledAt is null)
            existing.CalledAt = now;
        else if (newStatus is QueueStatus.Concluido or QueueStatus.Cancelado)
            existing.CompletedAt = now;

        await _db.UpdateTicketAsync(existing, ct);

        var updated = await _db.GetTicketAsync(id, ct) ?? existing;
        await BroadcastQueueChangesAsync(updated.Id, ct);
        return updated;
    }

    public async Task<QueueTicket?> GenerateTermsAsync(string id, GenerateTermsRequest request, CancellationToken ct = default)
    {
        var existing = await _db.GetTicketAsync(id, ct);
        if (existing is null)
            return null;

        if (request.Updates is not null)
        {
            ApplyUpdates(existing, request.Updates);
            existing.UpdatedAt = TimeHelper.NowBrazil();
            await _db.UpdateTicketAsync(existing, ct);
        }

        if (request.TermTypes.Count == 0)
            throw new ArgumentException("Selecione ao menos um termo para gerar.");

        var settings = await _db.GetSettingsAsync(ct);
        var shouldPrint = (request.PrintImmediately ?? settings.AutoPrintOnTiGenerate) && settings.PrintMode != "manual";

        await GenerateTermsInternalAsync(existing, request.TermTypes.Distinct().ToList(), shouldPrint, settings, ct);

        var updated = await _db.GetTicketAsync(id, ct) ?? existing;
        await BroadcastQueueChangesAsync(updated.Id, ct);
        return updated;
    }

    public async Task<PrintJob?> RequeuePrintForTermAsync(string termId, CancellationToken ct = default)
    {
        var term = await _db.GetTermAsync(termId, ct);
        if (term is null)
            return null;

        var ticket = await _db.GetTicketAsync(term.TicketId, ct);
        if (ticket is null)
            return null;

        var settings = await _db.GetSettingsAsync(ct);
        var targetMode = settings.PrintMode == "cups" ? "cups" : "windows-agent";
        var job = CreatePrintJobEntity(ticket, term, targetMode, autoPrint: true);
        await _db.InsertPrintJobAsync(job, ct);

        if (targetMode == "cups")
            _printDispatcher.NotifyNewJob();

        await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);
        await BroadcastQueueChangesAsync(ticket.Id, ct);
        return job;
    }

    private async Task GenerateTermsInternalAsync(
        QueueTicket ticket,
        List<TermType> termTypes,
        bool shouldAutoPrint,
        AppSettings settings,
        CancellationToken ct)
    {
        var anyCupsJob = false;

        foreach (var termType in termTypes)
        {
            var equipmentForTerm = termType == TermType.Devolucao
                ? (ticket.ReturnedEquipment ?? ticket.PrimaryEquipment)
                : ticket.PrimaryEquipment;

            var (docxPath, pdfPath, fileName) = await _templateService.GenerateAsync(ticket, termType, equipmentForTerm, ct);

            var term = new GeneratedTerm
            {
                Id = Guid.NewGuid().ToString("N"),
                TicketId = ticket.Id,
                TermType = termType,
                DocxPath = docxPath,
                PdfPath = pdfPath,
                FileName = fileName,
                CreatedAt = TimeHelper.NowBrazil()
            };
            await _db.InsertTermAsync(term, ct);

            var targetMode = settings.PrintMode == "cups" ? "cups" : "windows-agent";
            var canPrintFile = !string.IsNullOrWhiteSpace(pdfPath);
            var job = CreatePrintJobEntity(ticket, term, targetMode, autoPrint: shouldAutoPrint && canPrintFile);

            if (shouldAutoPrint && !canPrintFile)
            {
                job.Status = PrintJobStatus.Failed;
                job.ErrorMessage = "PDF não foi gerado (verifique se o LibreOffice está instalado no ambiente).";
            }

            await _db.InsertPrintJobAsync(job, ct);

            if (job.Status == PrintJobStatus.Pending && job.TargetMode == "cups")
                anyCupsJob = true;
        }

        if (anyCupsJob)
            _printDispatcher.NotifyNewJob();

        await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);
    }

    private static PrintJob CreatePrintJobEntity(QueueTicket ticket, GeneratedTerm term, string targetMode, bool autoPrint)
    {
        return new PrintJob
        {
            Id = Guid.NewGuid().ToString("N"),
            TermId = term.Id,
            TicketId = ticket.Id,
            TicketCode = ticket.TicketCode,
            EmployeeName = ticket.EmployeeName,
            TermType = term.TermType,
            PdfPath = term.PdfPath ?? string.Empty,
            DocxPath = term.DocxPath,
            Status = autoPrint ? PrintJobStatus.Pending : PrintJobStatus.Skipped,
            TargetMode = targetMode,
            CreatedAt = TimeHelper.NowBrazil()
        };
    }

    private static void ApplyUpdates(QueueTicket ticket, UpdateQueueTicketRequest request)
    {
        if (request.Reason.HasValue)
            ticket.Reason = request.Reason.Value;
        if (!string.IsNullOrWhiteSpace(request.EmployeeName))
            ticket.EmployeeName = request.EmployeeName.Trim();
        if (!string.IsNullOrWhiteSpace(request.Role))
            ticket.Role = request.Role.Trim();
        if (request.Project is not null)
            ticket.Project = request.Project.Trim();
        if (request.Notes is not null)
            ticket.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (request.PrimaryEquipment is not null)
            ticket.PrimaryEquipment = request.PrimaryEquipment;
        if (request.ReturnedEquipment is not null)
            ticket.ReturnedEquipment = request.ReturnedEquipment;
    }

    private static EquipmentData NormalizeEquipment(EquipmentData? input, AppSettings settings)
    {
        if (input is null)
        {
            return new EquipmentData
            {
                Itens = settings.DefaultItems,
                Quantidade = settings.DefaultQuantity
            };
        }

        return input with
        {
            Itens = string.IsNullOrWhiteSpace(input.Itens) ? settings.DefaultItems : input.Itens.Trim(),
            Quantidade = string.IsNullOrWhiteSpace(input.Quantidade) ? settings.DefaultQuantity : input.Quantidade.Trim(),
            Descricao = input.Descricao?.Trim() ?? string.Empty,
            Configuracao = input.Configuracao?.Trim() ?? string.Empty,
            NumeroSerie = input.NumeroSerie?.Trim() ?? string.Empty,
            Patrimonio = input.Patrimonio?.Trim() ?? string.Empty,
            Extras = input.Extras ?? []
        };
    }

    public async Task BroadcastQueueChangesAsync(string? ticketId = null, CancellationToken ct = default)
    {
        await _hub.Clients.All.SendAsync("QueueUpdated", ct);
        if (!string.IsNullOrWhiteSpace(ticketId))
            await _hub.Clients.Group($"ticket:{ticketId}").SendAsync("TicketUpdated", ticketId, ct);
    }
}
