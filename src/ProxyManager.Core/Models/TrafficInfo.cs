namespace ProxyManager.Core.Models;

public sealed class TrafficInfo
{
    public long Up { get; set; }
    public long Down { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
}
