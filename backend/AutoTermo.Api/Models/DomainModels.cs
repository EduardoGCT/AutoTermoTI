using System.Text.Json.Serialization;

namespace AutoTermo.Api.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisitReason
{
    Admissao,
    Devolucao,
    Manutencao
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum QueueStatus
{
    Aguardando,
    EmAtendimento,
    Concluido,
    Cancelado
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TermType
{
    Responsabilidade,
    Devolucao
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PrintJobStatus
{
    Pending,
    Printing,
    Printed,
    Failed,
    Skipped
}

public sealed record EquipmentRow
{
    public string NumeroSerie { get; init; } = string.Empty;
    public string Patrimonio { get; init; } = string.Empty;
}

public sealed record EquipmentData
{
    public string Itens { get; init; } = "NOTEBOOK, CARREGADOR";
    public string Quantidade { get; init; } = "2";
    public string Descricao { get; init; } = string.Empty;
    public string Configuracao { get; init; } = string.Empty;
    public string NumeroSerie { get; init; } = string.Empty;
    public string Patrimonio { get; init; } = string.Empty;
    public List<EquipmentRow> Extras { get; init; } = [];
}

public sealed record GeneratedTerm
{
    public string Id { get; init; } = string.Empty;
    public string TicketId { get; init; } = string.Empty;
    public TermType TermType { get; init; }
    public string DocxPath { get; init; } = string.Empty;
    public string? PdfPath { get; init; }
    public string FileName { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
    public PrintJobStatus LatestPrintStatus { get; set; } = PrintJobStatus.Pending;
    public string? LatestPrintError { get; set; }
}

public sealed record PrintJob
{
    public string Id { get; init; } = string.Empty;
    public string TermId { get; init; } = string.Empty;
    public string TicketId { get; init; } = string.Empty;
    public string TicketCode { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public TermType TermType { get; init; }
    public string PdfPath { get; init; } = string.Empty;
    public string DocxPath { get; init; } = string.Empty;
    public PrintJobStatus Status { get; set; }
    public string TargetMode { get; init; } = "windows-agent";
    public string? ErrorMessage { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? PrintedAt { get; set; }
}

public sealed record QueueTicket
{
    public string Id { get; init; } = string.Empty;
    public int TicketNumber { get; init; }
    public string TicketCode { get; init; } = string.Empty;
    public string TicketDate { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CalledAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public VisitReason Reason { get; set; }
    public QueueStatus Status { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Project { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public EquipmentData PrimaryEquipment { get; set; } = new();
    public EquipmentData? ReturnedEquipment { get; set; }
    public int QueuePosition { get; set; }
    public List<GeneratedTerm> GeneratedTerms { get; set; } = [];
}

public sealed record AppSettings
{
    public bool AutoPrintOnSubmit { get; set; } = true;
    public bool AutoPrintOnTiGenerate { get; set; } = true;
    public bool RequireSerialOrAssetForAutoPrint { get; set; } = false;
    public string PrintMode { get; set; } = "windows-agent"; // "windows-agent" | "cups" | "manual"
    public string CupsPrinterName { get; set; } = string.Empty;
    public string DefaultCity { get; set; } = "MACAÉ";
    public string DefaultProject { get; set; } = "MACAE 38";
    public string DefaultItems { get; set; } = "NOTEBOOK, CARREGADOR";
    public string DefaultQuantity { get; set; } = "2";
    public string PublicBaseUrl { get; set; } = string.Empty;
}

public sealed record CreateQueueTicketRequest
{
    public VisitReason Reason { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public string Project { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public EquipmentData? Equipment { get; init; }
}

public sealed record UpdateQueueTicketRequest
{
    public VisitReason? Reason { get; init; }
    public string? EmployeeName { get; init; }
    public string? Role { get; init; }
    public string? Project { get; init; }
    public string? Notes { get; init; }
    public EquipmentData? PrimaryEquipment { get; init; }
    public EquipmentData? ReturnedEquipment { get; init; }
}

public sealed record GenerateTermsRequest
{
    public List<TermType> TermTypes { get; init; } = [];
    public bool? PrintImmediately { get; init; }
    public UpdateQueueTicketRequest? Updates { get; init; }
}

public sealed record UpdateStatusRequest
{
    public QueueStatus Status { get; init; }
}

public sealed record PrintJobFailRequest
{
    public string ErrorMessage { get; init; } = string.Empty;
}

public sealed record QueueSummaryResponse
{
    public int WaitingCount { get; init; }
    public int InServiceCount { get; init; }
    public int CompletedTodayCount { get; init; }
    public int PendingPrintJobsCount { get; init; }
    public List<QueueTicket> Tickets { get; init; } = [];
}
