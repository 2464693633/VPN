namespace ProxyManager.Core.Models;

public sealed class ProxyTestResult
{
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = "";
    public TimeSpan Elapsed { get; init; }
    public string? ExitIp { get; init; }
}
