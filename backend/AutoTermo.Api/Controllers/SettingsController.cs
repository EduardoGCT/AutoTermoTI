using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using AutoTermo.Api.Data;
using AutoTermo.Api.Hubs;
using AutoTermo.Api.Models;
using AutoTermo.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace AutoTermo.Api.Controllers;

[ApiController]
[Route("api/settings")]
public sealed class SettingsController : ControllerBase
{
    private readonly SqliteDb _db;
    private readonly IHubContext<QueueHub> _hub;
    private readonly HostNetworkAddressService _hostNetworkAddress;

    public SettingsController(
        SqliteDb db,
        IHubContext<QueueHub> hub,
        HostNetworkAddressService hostNetworkAddress)
    {
        _db = db;
        _hub = hub;
        _hostNetworkAddress = hostNetworkAddress;
    }

    [HttpGet]
    public async Task<ActionResult<AppSettings>> Get(CancellationToken ct = default)
    {
        var settings = await _db.GetSettingsAsync(ct);
        return Ok(settings);
    }

    [HttpPut]
    public async Task<ActionResult<AppSettings>> Update([FromBody] AppSettings request, CancellationToken ct = default)
    {
        var normalized = request with
        {
            PrintMode = request.PrintMode is "cups" or "windows-agent" or "manual" ? request.PrintMode : "windows-agent",
            CupsPrinterName = request.CupsPrinterName?.Trim() ?? string.Empty,
            DefaultCity = string.IsNullOrWhiteSpace(request.DefaultCity) ? "MACAÉ" : request.DefaultCity.Trim(),
            DefaultProject = request.DefaultProject?.Trim() ?? string.Empty,
            DefaultItems = string.IsNullOrWhiteSpace(request.DefaultItems) ? "NOTEBOOK, CARREGADOR" : request.DefaultItems.Trim(),
            DefaultQuantity = string.IsNullOrWhiteSpace(request.DefaultQuantity) ? "2" : request.DefaultQuantity.Trim(),
            PublicBaseUrl = request.PublicBaseUrl?.Trim().TrimEnd('/') ?? string.Empty
        };

        var saved = await _db.SaveSettingsAsync(normalized, ct);
        await _hub.Clients.All.SendAsync("SettingsUpdated", saved, ct);
        return Ok(saved);
    }

    [HttpPut("host-address")]
    public IActionResult UpdateHostAddress([FromBody] HostAddressRequest request)
    {
        var ipAddress = request.IpAddress?.Trim();
        if (!string.IsNullOrEmpty(ipAddress) &&
            (!IPAddress.TryParse(ipAddress, out var parsedAddress) ||
             parsedAddress.AddressFamily != AddressFamily.InterNetwork ||
             IPAddress.IsLoopback(parsedAddress) ||
             ipAddress.StartsWith("169.254.", StringComparison.Ordinal)))
        {
            return BadRequest(new { error = "Informe um endereço IPv4 válido da rede local." });
        }

        _hostNetworkAddress.Report(string.IsNullOrEmpty(ipAddress) ? null : ipAddress);
        return NoContent();
    }

    [HttpGet("network-info")]
    public async Task<ActionResult<object>> GetNetworkInfo(CancellationToken ct = default)
    {
        var settings = await _db.GetSettingsAsync(ct);
        var envBaseUrl = Environment.GetEnvironmentVariable("PUBLIC_BASE_URL");
        var port = HttpContext.Connection.LocalPort > 0 ? HttpContext.Connection.LocalPort : 8080;
        var hostAddressStatus = _hostNetworkAddress.GetStatus();
        var isContainer = System.IO.File.Exists("/.dockerenv") ||
            string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase);

        var ips = new List<string>();
        if (!isContainer && !hostAddressStatus.IsFresh)
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !System.Net.IPAddress.IsLoopback(ua.Address))
                    {
                        var ip = ua.Address.ToString();
                        if (!ip.StartsWith("169.254.", StringComparison.Ordinal))
                            ips.Add(ip);
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(hostAddressStatus.IpAddress))
            ips.Insert(0, hostAddressStatus.IpAddress);

        var suggestedUrls = ips
            .Distinct()
            .Select(ip => $"http://{ip}:{port}")
            .ToList();

        var requestOrigin = $"{Request.Scheme}://{Request.Host}";
        var effectiveBaseUrl = !string.IsNullOrWhiteSpace(hostAddressStatus.IpAddress)
            ? $"http://{hostAddressStatus.IpAddress}:{port}"
            : hostAddressStatus.IsFresh
                ? requestOrigin
                : !string.IsNullOrWhiteSpace(settings.PublicBaseUrl)
                    ? settings.PublicBaseUrl
                    : !string.IsNullOrWhiteSpace(envBaseUrl)
                        ? envBaseUrl.TrimEnd('/')
                        : suggestedUrls.FirstOrDefault() ?? requestOrigin;
        var hostAddressDetected = !string.IsNullOrWhiteSpace(hostAddressStatus.IpAddress) ||
            (!isContainer && ips.Count > 0);

        return Ok(new
        {
            effectiveBaseUrl,
            suggestedUrls,
            requestOrigin,
            hostAddressDetected,
            canGenerateQr = hostAddressStatus.IsFresh
                ? hostAddressDetected
                : hostAddressDetected || !string.IsNullOrWhiteSpace(settings.PublicBaseUrl) || !string.IsNullOrWhiteSpace(envBaseUrl)
        });
    }

    public sealed record HostAddressRequest
    {
        public string? IpAddress { get; init; }
    }
}
