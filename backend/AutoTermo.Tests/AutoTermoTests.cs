using AutoTermo.Api.Data;
using AutoTermo.Api.Hubs;
using AutoTermo.Api.Models;
using AutoTermo.Api.Services;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AutoTermo.Tests;

public sealed class AutoTermoTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _templatesDir;

    public AutoTermoTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"autotermo-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);

        // Locate Templates copied to test output or source directory
        var baseDirTemplates = Path.Combine(AppContext.BaseDirectory, "Templates");
        var sourceTemplates = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoTermo.Api", "Templates"));
        _templatesDir = Directory.Exists(baseDirTemplates) ? baseDirTemplates : sourceTemplates;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore cleanup errors on temp files
        }
    }

    [Fact]
    public void HostNetworkAddressService_UsesRecentReports_AndExpiresThem()
    {
        var clock = new TestTimeProvider(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
        var service = new HostNetworkAddressService(clock);

        service.Report("192.168.1.25");
        var current = service.GetStatus();

        Assert.True(current.IsFresh);
        Assert.Equal("192.168.1.25", current.IpAddress);

        clock.Advance(TimeSpan.FromSeconds(46));
        var expired = service.GetStatus();

        Assert.False(expired.IsFresh);
        Assert.Null(expired.IpAddress);
    }

    [Fact]
    public void HostNetworkAddressService_CanReportNoAvailableAddress()
    {
        var clock = new TestTimeProvider(DateTimeOffset.UtcNow);
        var service = new HostNetworkAddressService(clock);

        service.Report(null);
        var status = service.GetStatus();

        Assert.True(status.IsFresh);
        Assert.Null(status.IpAddress);
    }

    [Fact]
    public async Task TermTemplateService_Fills_Both_Templates_And_Extra_Rows()
    {
        var service = new TermTemplateService(_templatesDir, Path.Combine(_tempDir, "gen"), NullLogger<TermTemplateService>.Instance);

        var ticket = new QueueTicket
        {
            Id = "t1",
            TicketNumber = 1,
            TicketCode = "#01",
            TicketDate = "2026-12-10",
            EmployeeName = "Maria Clara Souza",
            Role = "Analista de TI",
            Project = "MACAE 38"
        };

        var equipment = new EquipmentData
        {
            Itens = "NOTEBOOK, CARREGADOR",
            Quantidade = "2",
            Descricao = "LENOVO THINKPAD E14",
            Configuracao = "I5 16GB 512GB",
            NumeroSerie = "SN-001",
            Patrimonio = "PAT-100",
            Extras = [new EquipmentRow { NumeroSerie = "SN-002", Patrimonio = "PAT-200" }]
        };

        foreach (var termType in new[] { TermType.Responsabilidade, TermType.Devolucao })
        {
            var (docxPath, _, _) = await service.GenerateAsync(ticket, termType, equipment);
            Assert.True(File.Exists(docxPath));

            using var doc = WordprocessingDocument.Open(docxPath, false);
            var text = doc.MainDocumentPart!.Document.Body!.InnerText;

            Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
            Assert.DoesNotContain("}}", text, StringComparison.Ordinal);
            Assert.Contains("MARIA CLARA SOUZA", text, StringComparison.Ordinal);
            Assert.Contains("ANALISTA DE TI", text, StringComparison.Ordinal);
            Assert.Contains("MACAE 38", text, StringComparison.Ordinal);
            Assert.Contains("LENOVO THINKPAD E14", text, StringComparison.Ordinal);
            Assert.Contains("I5 16GB 512GB", text, StringComparison.Ordinal);
            Assert.Contains("SN-001", text, StringComparison.Ordinal);
            Assert.Contains("PAT-100", text, StringComparison.Ordinal);
            Assert.Contains("SN-002", text, StringComparison.Ordinal);
            Assert.Contains("PAT-200", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task QueueService_Handles_Admissao_Devolucao_And_Manutencao_With_Print_Queue()
    {
        var db = new SqliteDb(Path.Combine(_tempDir, "test.db"));
        var hub = new FakeHubContext();
        var templates = new TermTemplateService(_templatesDir, Path.Combine(_tempDir, "gen"), NullLogger<TermTemplateService>.Instance);
        var dispatcher = new PrintDispatcherService(db, hub, NullLogger<PrintDispatcherService>.Instance);
        var queue = new QueueService(db, templates, dispatcher, hub);

        // 1. Admissao -> gera Responsabilidade automaticamente e entra na fila de impressao
        var t1 = await queue.CreateTicketAsync(new CreateQueueTicketRequest
        {
            Reason = VisitReason.Admissao,
            EmployeeName = "João Pedro",
            Role = "Engenheiro",
            Project = "MACAE 38",
            Equipment = new EquipmentData { Descricao = "LENOVO E14", NumeroSerie = "PE001", Patrimonio = "01001" }
        });

        Assert.Equal("#01", t1.TicketCode);
        Assert.Equal(1, t1.QueuePosition);
        Assert.Single(t1.GeneratedTerms);
        Assert.Equal(TermType.Responsabilidade, t1.GeneratedTerms[0].TermType);

        // 2. Devolucao -> gera Devolucao automaticamente e fica na posicao 2
        var t2 = await queue.CreateTicketAsync(new CreateQueueTicketRequest
        {
            Reason = VisitReason.Devolucao,
            EmployeeName = "Ana Lima",
            Role = "Técnica",
            Project = "MACAE 38",
            Equipment = new EquipmentData { Descricao = "LENOVO E14", NumeroSerie = "PE002", Patrimonio = "01002" }
        });

        Assert.Equal("#02", t2.TicketCode);
        Assert.Equal(2, t2.QueuePosition);
        Assert.Single(t2.GeneratedTerms);
        Assert.Equal(TermType.Devolucao, t2.GeneratedTerms[0].TermType);

        // 3. Manutencao -> nao gera termo na entrada
        var t3 = await queue.CreateTicketAsync(new CreateQueueTicketRequest
        {
            Reason = VisitReason.Manutencao,
            EmployeeName = "Carlos Silva",
            Role = "Planejador",
            Project = "MACAE 38",
            Notes = "Teclado falhando"
        });

        Assert.Equal("#03", t3.TicketCode);
        Assert.Equal(3, t3.QueuePosition);
        Assert.Empty(t3.GeneratedTerms);

        // TI realiza troca na manutencao: gera Devolucao do antigo + Responsabilidade do novo
        var t3AfterSwap = await queue.GenerateTermsAsync(t3.Id, new GenerateTermsRequest
        {
            TermTypes = [TermType.Devolucao, TermType.Responsabilidade],
            PrintImmediately = true,
            Updates = new UpdateQueueTicketRequest
            {
                ReturnedEquipment = new EquipmentData { Descricao = "LENOVO E14", NumeroSerie = "OLD-1", Patrimonio = "PAT-OLD" },
                PrimaryEquipment = new EquipmentData { Descricao = "LENOVO E14", NumeroSerie = "NEW-2", Patrimonio = "PAT-NEW" }
            }
        });

        Assert.NotNull(t3AfterSwap);
        Assert.Equal(2, t3AfterSwap!.GeneratedTerms.Count);
        Assert.Contains(t3AfterSwap.GeneratedTerms, x => x.TermType == TermType.Devolucao);
        Assert.Contains(t3AfterSwap.GeneratedTerms, x => x.TermType == TermType.Responsabilidade);

        // Note: without LibreOffice installed locally, print jobs are marked Failed (no PDF),
        // while still creating the PrintJob records in FIFO order for all 4 generated terms.
        var jobs = await db.ListPrintJobsAsync();
        Assert.Equal(4, jobs.Count);
    }

    private sealed class FakeHubContext : IHubContext<QueueHub>
    {
        public IHubClients Clients { get; } = new FakeHubClients();
        public IGroupManager Groups { get; } = new FakeGroupManager();
    }

    private sealed class FakeHubClients : IHubClients
    {
        private static readonly IClientProxy Proxy = new FakeClientProxy();
        public IClientProxy All => Proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy;
        public IClientProxy Client(string connectionId) => Proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy;
        public IClientProxy Group(string groupName) => Proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy;
        public IClientProxy User(string userId) => Proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy;
    }

    private sealed class FakeClientProxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakeGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now += duration;
    }
}
