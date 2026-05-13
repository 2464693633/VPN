namespace ProxyManager.Core.Models;

public sealed class ConnectionsResponse
{
    public List<ConnectionInfo> Connections { get; set; } = [];
    public long DownloadTotal { get; set; }
    public long UploadTotal { get; set; }
}

public sealed class ConnectionInfo
{
    public string Id { get; set; } = "";
    public string Network { get; set; } = "";
    public string Type { get; set; } = "";
    public string Source { get; set; } = "";
    public string Destination { get; set; } = "";
    public ConnectionMetadata Metadata { get; set; } = new();
    public List<string> Chains { get; set; } = [];
    public string Rule { get; set; } = "";
    public string RulePayload { get; set; } = "";
    public long Download { get; set; }
    public long Upload { get; set; }
    public DateTimeOffset? Start { get; set; }
}

public sealed class ConnectionMetadata
{
    public string Network { get; set; } = "";
    public string Type { get; set; } = "";
    public string SourceIp { get; set; } = "";
    public int SourcePort { get; set; }
    public string DestinationIp { get; set; } = "";
    public int DestinationPort { get; set; }
    public string Host { get; set; } = "";
    public string Process { get; set; } = "";
    public string ProcessPath { get; set; } = "";
}
