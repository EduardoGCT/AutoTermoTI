namespace AutoTermo.Api.Services;

public sealed class HostNetworkAddressService(TimeProvider timeProvider)
{
    private static readonly TimeSpan ReportFreshness = TimeSpan.FromSeconds(45);
    private readonly object _lock = new();
    private string? _ipAddress;
    private DateTimeOffset _reportedAt;
    private bool _hasReport;

    public void Report(string? ipAddress)
    {
        lock (_lock)
        {
            _ipAddress = ipAddress;
            _reportedAt = timeProvider.GetUtcNow();
            _hasReport = true;
        }
    }

    public HostNetworkAddressStatus GetStatus()
    {
        lock (_lock)
        {
            var isFresh = _hasReport && timeProvider.GetUtcNow() - _reportedAt <= ReportFreshness;
            return new HostNetworkAddressStatus(isFresh, isFresh ? _ipAddress : null);
        }
    }
}

public sealed record HostNetworkAddressStatus(bool IsFresh, string? IpAddress);
