using System.Diagnostics;
using System.Threading.Channels;
using AutoTermo.Api.Data;
using AutoTermo.Api.Hubs;
using AutoTermo.Api.Models;
using Microsoft.AspNetCore.SignalR;

namespace AutoTermo.Api.Services;

public sealed class PrintDispatcherService : BackgroundService
{
    private readonly SqliteDb _db;
    private readonly IHubContext<QueueHub> _hub;
    private readonly ILogger<PrintDispatcherService> _logger;
    private readonly Channel<bool> _wakeup = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropOldest
    });

    public PrintDispatcherService(SqliteDb db, IHubContext<QueueHub> hub, ILogger<PrintDispatcherService> logger)
    {
        _db = db;
        _hub = hub;
        _logger = logger;
    }

    public void NotifyNewJob() => _wakeup.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingCupsJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no loop do PrintDispatcherService.");
            }

            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            delayCts.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await _wakeup.Reader.WaitToReadAsync(delayCts.Token);
                while (_wakeup.Reader.TryRead(out _)) { }
            }
            catch (OperationCanceledException)
            {
                // Periodic wakeup
            }
        }
    }

    private async Task ProcessPendingCupsJobsAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var job = await _db.ClaimNextPendingPrintJobAsync("cups", ct);
            if (job is null)
                break;

            await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);

            try
            {
                if (string.IsNullOrWhiteSpace(job.PdfPath) || !File.Exists(job.PdfPath))
                    throw new FileNotFoundException("Arquivo PDF não encontrado para impressão.", job.PdfPath);

                var settings = await _db.GetSettingsAsync(ct);
                await SendToCupsAsync(job.PdfPath, settings.CupsPrinterName, ct);

                job.Status = PrintJobStatus.Printed;
                job.PrintedAt = TimeHelper.NowBrazil();
                job.ErrorMessage = null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Falha ao imprimir job {JobId} via CUPS", job.Id);
                job.Status = PrintJobStatus.Failed;
                job.ErrorMessage = ex.Message;
            }

            await _db.UpdatePrintJobAsync(job, ct);
            await _hub.Clients.All.SendAsync("PrintJobsUpdated", ct);
            await _hub.Clients.All.SendAsync("QueueUpdated", ct);
        }
    }

    private static async Task SendToCupsAsync(string pdfPath, string? printerName, CancellationToken ct)
    {
        var lpExec = File.Exists("/usr/bin/lp") ? "/usr/bin/lp" : "lp";
        var psi = new ProcessStartInfo
        {
            FileName = lpExec,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (!string.IsNullOrWhiteSpace(printerName))
        {
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(printerName.Trim());
        }
        psi.ArgumentList.Add(pdfPath);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Comando 'lp' (CUPS) não disponível neste ambiente.");

        var stdOutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stdErrTask = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        var stdOut = await stdOutTask;
        var stdErr = await stdErrTask;

        if (process.ExitCode != 0)
        {
            var details = string.IsNullOrWhiteSpace(stdErr) ? stdOut : stdErr;
            throw new InvalidOperationException($"Erro CUPS (exit {process.ExitCode}): {details.Trim()}");
        }
    }
}
