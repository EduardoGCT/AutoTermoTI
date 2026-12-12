using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using AutoTermo.Api.Models;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace AutoTermo.Api.Services;

public sealed class TermTemplateService
{
    private readonly string _templatesDir;
    private readonly string _generatedDir;
    private readonly ILogger<TermTemplateService> _logger;
    private static readonly SemaphoreSlim LibreOfficeLock = new(1, 1);

    public TermTemplateService(string templatesDir, string generatedDir, ILogger<TermTemplateService> logger)
    {
        _templatesDir = templatesDir;
        _generatedDir = generatedDir;
        _logger = logger;
        Directory.CreateDirectory(_generatedDir);
    }

    public string GetTemplatePath(TermType termType)
    {
        var fileName = termType == TermType.Responsabilidade
            ? "termo-responsabilidade.docx"
            : "termo-devolucao.docx";
        return Path.Combine(_templatesDir, fileName);
    }

    public async Task<(string DocxPath, string? PdfPath, string BaseFileName)> GenerateAsync(
        QueueTicket ticket,
        TermType termType,
        EquipmentData equipment,
        CancellationToken ct = default)
    {
        var templatePath = GetTemplatePath(termType);
        if (!File.Exists(templatePath))
            throw new FileNotFoundException($"Template não encontrado: {templatePath}");

        var dateFolder = Path.Combine(_generatedDir, ticket.TicketDate);
        Directory.CreateDirectory(dateFolder);

        var safeName = SanitizeFileName(ticket.EmployeeName);
        var typeTag = termType == TermType.Responsabilidade ? "RESPONSABILIDADE" : "DEVOLUCAO";
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var baseName = $"{ticket.TicketDate}_{ticket.TicketNumber:D2}_{typeTag}_{safeName}_{uniqueSuffix}";

        var docxPath = Path.Combine(dateFolder, $"{baseName}.docx");
        File.Copy(templatePath, docxPath, overwrite: true);

        FillDocx(docxPath, ticket, equipment);

        var pdfPath = await ConvertDocxToPdfAsync(docxPath, dateFolder, ct);
        var finalName = pdfPath is not null ? Path.GetFileName(pdfPath) : Path.GetFileName(docxPath);
        return (docxPath, pdfPath, finalName);
    }

    private static void FillDocx(string docxPath, QueueTicket ticket, EquipmentData equipment)
    {
        var (day, month, year) = TimeHelper.TodayPartsPtBr();

        var replacements = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["{{PROJETO}}"] = TimeHelper.ToUpperPtBr(ticket.Project),
            ["{{CARGO}}"] = TimeHelper.ToUpperPtBr(ticket.Role),
            ["{{NOME}}"] = TimeHelper.ToUpperPtBr(ticket.EmployeeName),
            ["{{ITENS}}"] = TimeHelper.ToUpperPtBr(string.IsNullOrWhiteSpace(equipment.Itens) ? "NOTEBOOK, CARREGADOR" : equipment.Itens),
            ["{{QUANTIDADE}}"] = string.IsNullOrWhiteSpace(equipment.Quantidade) ? "1" : equipment.Quantidade.Trim(),
            ["{{DESCRICAO}}"] = TimeHelper.ToUpperPtBr(equipment.Descricao),
            ["{{CONFIGURACAO}}"] = TimeHelper.ToUpperPtBr(equipment.Configuracao),
            ["{{DIA}}"] = day,
            ["{{MES}}"] = month,
            ["{{ANO}}"] = year,
            ["{{NUMERO_SERIE}}"] = TimeHelper.ToUpperPtBr(equipment.NumeroSerie),
            ["{{PATRIMONIO}}"] = TimeHelper.ToUpperPtBr(equipment.Patrimonio)
        };

        using var doc = WordprocessingDocument.Open(docxPath, true);
        var mainPart = doc.MainDocumentPart ?? throw new InvalidOperationException("Documento sem MainDocumentPart.");

        // Expand extra equipment rows in table before replacing {{NUMERO_SERIE}} / {{PATRIMONIO}}
        if (equipment.Extras is { Count: > 0 } && mainPart.Document.Body is not null)
        {
            var templateRow = mainPart.Document.Body
                .Descendants<TableRow>()
                .FirstOrDefault(r => r.InnerText.Contains("{{NUMERO_SERIE}}", StringComparison.Ordinal) ||
                                     r.InnerText.Contains("{{PATRIMONIO}}", StringComparison.Ordinal));

            if (templateRow is not null)
            {
                OpenXmlElement anchor = templateRow;
                foreach (var extra in equipment.Extras)
                {
                    if (string.IsNullOrWhiteSpace(extra.NumeroSerie) && string.IsNullOrWhiteSpace(extra.Patrimonio))
                        continue;

                    var clonedRow = (TableRow)templateRow.CloneNode(true);
                    ReplaceInElement(clonedRow, new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["{{NUMERO_SERIE}}"] = TimeHelper.ToUpperPtBr(extra.NumeroSerie),
                        ["{{PATRIMONIO}}"] = TimeHelper.ToUpperPtBr(extra.Patrimonio)
                    });
                    anchor.InsertAfterSelf(clonedRow);
                    anchor = clonedRow;
                }
            }
        }

        if (mainPart.Document.Body is not null)
            ReplaceInElement(mainPart.Document.Body, replacements);

        foreach (var header in mainPart.HeaderParts)
        {
            if (header.Header is not null)
                ReplaceInElement(header.Header, replacements);
        }

        foreach (var footer in mainPart.FooterParts)
        {
            if (footer.Footer is not null)
                ReplaceInElement(footer.Footer, replacements);
        }

        mainPart.Document.Save();
    }

    private static void ReplaceInElement(OpenXmlElement root, IReadOnlyDictionary<string, string> replacements)
    {
        foreach (var textNode in root.Descendants<Text>())
        {
            var current = textNode.Text;
            if (string.IsNullOrEmpty(current))
                continue;

            var updated = current;
            foreach (var (token, value) in replacements)
            {
                if (updated.Contains(token, StringComparison.Ordinal))
                    updated = updated.Replace(token, value, StringComparison.Ordinal);
            }

            if (!string.Equals(current, updated, StringComparison.Ordinal))
            {
                textNode.Text = updated;
                if (updated.StartsWith(' ') || updated.EndsWith(' '))
                    textNode.Space = SpaceProcessingModeValues.Preserve;
            }
        }
    }

    private async Task<string?> ConvertDocxToPdfAsync(string docxPath, string outDir, CancellationToken ct)
    {
        var sofficePath = ResolveLibreOfficeExecutable();
        if (sofficePath is null)
        {
            _logger.LogWarning("LibreOffice (soffice) não encontrado no ambiente; mantendo apenas DOCX em {DocxPath}", docxPath);
            return null;
        }

        await LibreOfficeLock.WaitAsync(ct);
        try
        {
            var profileDir = Path.Combine(Path.GetTempPath(), "autotermo-lo-profile");
            Directory.CreateDirectory(profileDir);
            var profileUri = new Uri(profileDir).AbsoluteUri;

            var psi = new ProcessStartInfo
            {
                FileName = sofficePath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add($"-env:UserInstallation={profileUri}");
            psi.ArgumentList.Add("--headless");
            psi.ArgumentList.Add("--norestore");
            psi.ArgumentList.Add("--convert-to");
            psi.ArgumentList.Add("pdf");
            psi.ArgumentList.Add("--outdir");
            psi.ArgumentList.Add(outDir);
            psi.ArgumentList.Add(docxPath);

            using var process = Process.Start(psi)
                ?? throw new InvalidOperationException("Falha ao iniciar processo do LibreOffice.");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(45));

            var stdOutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stdErrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token);

            var stdOut = await stdOutTask;
            var stdErr = await stdErrTask;

            var expectedPdf = Path.ChangeExtension(docxPath, ".pdf");
            if (process.ExitCode != 0 || !File.Exists(expectedPdf))
            {
                _logger.LogError(
                    "Erro ao converter DOCX para PDF (exit={ExitCode}). StdOut={StdOut} StdErr={StdErr}",
                    process.ExitCode, stdOut, stdErr);
                return null;
            }

            return expectedPdf;
        }
        finally
        {
            LibreOfficeLock.Release();
        }
    }

    private static string? ResolveLibreOfficeExecutable()
    {
        var candidates = new[]
        {
            "soffice",
            "/usr/bin/soffice",
            "/usr/bin/libreoffice",
            @"C:\Program Files\LibreOffice\program\soffice.exe",
            @"C:\Program Files (x86)\LibreOffice\program\soffice.exe"
        };

        foreach (var candidate in candidates)
        {
            if (Path.IsPathRooted(candidate))
            {
                if (File.Exists(candidate))
                    return candidate;
                continue;
            }

            var pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var full = Path.Combine(dir.Trim(), OperatingSystem.IsWindows() ? $"{candidate}.exe" : candidate);
                if (File.Exists(full))
                    return full;
            }
        }

        return null;
    }

    private static string SanitizeFileName(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "COLABORADOR";

        var normalized = input.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in normalized)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;

            if (char.IsLetterOrDigit(ch))
                sb.Append(char.ToUpperInvariant(ch));
            else if (ch is ' ' or '-' or '_')
                sb.Append('_');
        }

        var cleaned = Regex.Replace(sb.ToString(), "_+", "_").Trim('_');
        return string.IsNullOrEmpty(cleaned) ? "COLABORADOR" : cleaned[..Math.Min(cleaned.Length, 40)];
    }
}
