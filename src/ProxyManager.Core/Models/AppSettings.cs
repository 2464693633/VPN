using System.Security.Cryptography;

namespace ProxyManager.Core.Models;

public class AppSettings
{
    public ProxyMode Mode { get; set; } = ProxyMode.Rule;
    public Guid? DefaultProxyServerId { get; set; }
    public List<ProxyServer> ProxyServers { get; set; } = [];
    public List<ProcessRule> ProcessRules { get; set; } = [];
    public List<string> GlobalModeExclusions { get; set; } = ["explorer.exe", "svchost.exe", "lsass.exe"];
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public string LogLevel { get; set; } = "info";
    public string SingBoxApiAddress { get; set; } = "127.0.0.1:9090";
    public string ClashApiSecret { get; set; } = GenerateSecret();
    public string TunInterfacePrefix { get; set; } = "ProxyTun";

    public static string GenerateSecret()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    }
}
