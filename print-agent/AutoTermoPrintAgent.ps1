param(
    [string]$ServerUrl = "http://localhost:8080",
    [string]$PrinterName = "",
    [int]$PollIntervalSeconds = 2,
    [switch]$NetworkOnly
)

$ErrorActionPreference = "Stop"
$ServerUrl = $ServerUrl.TrimEnd("/")

$tempDir = Join-Path $env:TEMP "AutoTermoPrintAgent"
New-Item -ItemType Directory -Force -Path $tempDir | Out-Null

function Resolve-PdfPrinterTool {
    $candidates = @(
        (Join-Path $PSScriptRoot "SumatraPDF.exe"),
        (Join-Path $env:LOCALAPPDATA "SumatraPDF\SumatraPDF.exe"),
        "C:\Program Files\SumatraPDF\SumatraPDF.exe",
        "C:\Program Files (x86)\SumatraPDF\SumatraPDF.exe"
    )
    foreach ($path in $candidates) {
        if ($path -and (Test-Path $path)) {
            return @{ Type = "SumatraPDF"; Path = $path }
        }
    }

    $acrobatCandidates = @(
        "C:\Program Files\Adobe\Acrobat DC\Acrobat\Acrobat.exe",
        "C:\Program Files (x86)\Adobe\Acrobat Reader DC\Reader\AcroRd32.exe",
        "C:\Program Files\Adobe\Acrobat Reader DC\Reader\AcroRd32.exe"
    )
    foreach ($path in $acrobatCandidates) {
        if (Test-Path $path) {
            return @{ Type = "Acrobat"; Path = $path }
        }
    }

    return @{ Type = "ShellVerb"; Path = "" }
}

function Invoke-SilentPdfPrint([string]$pdfPath, [string]$targetPrinter) {
    $tool = Resolve-PdfPrinterTool

    if ($tool.Type -eq "SumatraPDF") {
        $argsList = if ([string]::IsNullOrWhiteSpace($targetPrinter)) {
            @("-print-to-default", "-silent", "`"$pdfPath`"")
        } else {
            @("-print-to", "`"$targetPrinter`"", "-silent", "`"$pdfPath`"")
        }
        $proc = Start-Process -FilePath $tool.Path -ArgumentList $argsList -Wait -PassThru -NoNewWindow
        if ($proc.ExitCode -ne 0) {
            throw "SumatraPDF retornou codigo $($proc.ExitCode)"
        }
        return
    }

    if ($tool.Type -eq "Acrobat") {
        $argsList = if ([string]::IsNullOrWhiteSpace($targetPrinter)) {
            @("/p", "/h", "`"$pdfPath`"")
        } else {
            @("/t", "`"$pdfPath`"", "`"$targetPrinter`"")
        }
        Start-Process -FilePath $tool.Path -ArgumentList $argsList -WindowStyle Hidden
        Start-Sleep -Seconds 4
        return
    }

    # Fallback: Windows default Print verb for .pdf
    Start-Process -FilePath $pdfPath -Verb Print -WindowStyle Hidden
    Start-Sleep -Seconds 4
}

function Get-HostLanIPv4 {
    $interfaceMetrics = @{}
    foreach ($interface in @(Get-NetIPInterface -AddressFamily IPv4 -ErrorAction SilentlyContinue)) {
        $interfaceMetrics[[int]$interface.InterfaceIndex] = [int]$interface.InterfaceMetric
    }

    $routes = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
        Where-Object { $_.NextHop -ne '0.0.0.0' })
    foreach ($route in ($routes | Sort-Object { [int]$_.RouteMetric + [int]$interfaceMetrics[[int]$_.InterfaceIndex] })) {
        $adapter = Get-NetAdapter -InterfaceIndex $route.InterfaceIndex -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -eq $adapter -or
            $adapter.Status -ne 'Up' -or
            "$($adapter.Name) $($adapter.InterfaceDescription)" -match 'vEthernet|Docker|WSL|Virtual|VMware|VirtualBox|TAP|TUN') {
            continue
        }

        foreach ($address in @(Get-NetIPAddress -AddressFamily IPv4 -InterfaceIndex $route.InterfaceIndex -AddressState Preferred -ErrorAction SilentlyContinue)) {
            $ipAddress = $address.IPAddress
            if ($ipAddress -match '^(10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.)') {
                return $ipAddress
            }
        }
    }

    return $null
}

if ($NetworkOnly) {
    Write-Host "==============================================" -ForegroundColor Cyan
    Write-Host " AutoTermo TI - Atualizador automatico do QR Code" -ForegroundColor Cyan
    Write-Host " Servidor: $ServerUrl"
    Write-Host " Deixe esta janela aberta enquanto usar o sistema."
    Write-Host "==============================================" -ForegroundColor Cyan
} else {
    Write-Host "==============================================" -ForegroundColor Cyan
    Write-Host " AutoTermo TI - Agente de Impressao Windows" -ForegroundColor Cyan
    Write-Host " Servidor: $ServerUrl"
    Write-Host " Impressora: $(if ([string]::IsNullOrWhiteSpace($PrinterName)) { '(Padrao do Windows)' } else { $PrinterName })"
    Write-Host "==============================================" -ForegroundColor Cyan
}

$lastNetworkReportAt = [DateTimeOffset]::MinValue
$lastReportedIp = [string]::Empty

while ($true) {
    $now = [DateTimeOffset]::UtcNow
    if (($now - $lastNetworkReportAt).TotalSeconds -ge 15) {
        try {
            $ipAddress = Get-HostLanIPv4
            $body = @{ ipAddress = $ipAddress } | ConvertTo-Json -Compress
            Invoke-RestMethod -Uri "$ServerUrl/api/settings/host-address" -Method Put -ContentType "application/json" -Body $body -TimeoutSec 5 | Out-Null
            if ($ipAddress -ne $lastReportedIp) {
                Write-Host "[$(Get-Date -Format 'HH:mm:ss')] IP detectado para o QR Code: $(if ($ipAddress) { $ipAddress } else { 'indisponivel' })" -ForegroundColor Cyan
                $lastReportedIp = $ipAddress
            }
        }
        catch {
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Nao foi possivel atualizar o IP do QR Code; tentando novamente. ($($_.Exception.Message))" -ForegroundColor DarkGray
        }
        $lastNetworkReportAt = $now
    }

    if ($NetworkOnly) {
        Start-Sleep -Seconds $PollIntervalSeconds
        continue
    }

    try {
        $response = Invoke-WebRequest -Uri "$ServerUrl/api/print-jobs/claim-next?mode=windows-agent" -Method Post -UseBasicParsing -TimeoutSec 10
        if ($response.StatusCode -eq 204 -or [string]::IsNullOrWhiteSpace($response.Content)) {
            Start-Sleep -Seconds $PollIntervalSeconds
            continue
        }

        $job = $response.Content | ConvertFrom-Json
        Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Imprimindo $($job.ticketCode) - $($job.employeeName) ($($job.termType))..." -ForegroundColor Yellow

        $localPdf = Join-Path $tempDir "$($job.id).pdf"
        try {
            Invoke-WebRequest -Uri "$ServerUrl/api/terms/$($job.termId)/pdf" -OutFile $localPdf -UseBasicParsing -TimeoutSec 30
            Invoke-SilentPdfPrint -pdfPath $localPdf -targetPrinter $PrinterName

            Invoke-RestMethod -Uri "$ServerUrl/api/print-jobs/$($job.id)/complete" -Method Post -TimeoutSec 10 | Out-Null
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Impresso com sucesso: $($job.ticketCode)" -ForegroundColor Green
        }
        catch {
            $errMsg = $_.Exception.Message
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Falha ao imprimir $($job.ticketCode): $errMsg" -ForegroundColor Red
            $body = @{ errorMessage = $errMsg } | ConvertTo-Json
            try {
                Invoke-RestMethod -Uri "$ServerUrl/api/print-jobs/$($job.id)/fail" -Method Post -ContentType "application/json" -Body $body -TimeoutSec 10 | Out-Null
            } catch {}
        }
        finally {
            if (Test-Path $localPdf) {
                Remove-Item $localPdf -Force -ErrorAction SilentlyContinue
            }
        }
    }
    catch {
        Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Aguardando servidor em $ServerUrl... ($($_.Exception.Message))" -ForegroundColor DarkGray
        Start-Sleep -Seconds 5
    }
}
