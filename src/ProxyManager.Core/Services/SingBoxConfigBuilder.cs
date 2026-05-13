using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.IO;
using System.Text.RegularExpressions;
using ProxyManager.Core.Models;
using ProxyManager.Core.Security;

namespace ProxyManager.Core.Services;

public sealed class SingBoxConfigBuilder
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string Build(AppSettings settings, string runtimeDirectory, string tunInterfaceName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(runtimeDirectory);

        var defaultProxy = ResolveDefaultProxy(settings);
        var root = new JsonObject
        {
            ["log"] = new JsonObject
            {
                ["level"] = settings.LogLevel,
                ["output"] = Path.Combine(runtimeDirectory, "sing-box.log").Replace('\\', '/'),
                ["timestamp"] = true
            },
            ["dns"] = CreateDns(),
            ["inbounds"] = new JsonArray(CreateTunInbound(tunInterfaceName)),
            ["outbounds"] = CreateOutbounds(settings, defaultProxy),
            ["route"] = CreateRoute(settings),
            ["experimental"] = new JsonObject
            {
                ["clash_api"] = new JsonObject
                {
                    ["external_controller"] = settings.SingBoxApiAddress.StartsWith("127.0.0.1:", StringComparison.Ordinal)
                        ? settings.SingBoxApiAddress
                        : "127.0.0.1:9090",
                    ["secret"] = settings.ClashApiSecret
                }
            }
        };

        return root.ToJsonString(JsonOptions);
    }

    public async Task<string> WriteConfigAsync(AppSettings settings, string runtimeDirectory, string tunInterfaceName, CancellationToken ct = default)
    {
        var config = Build(settings, runtimeDirectory, tunInterfaceName);
        var path = Path.Combine(runtimeDirectory, "config.json");
        await File.WriteAllTextAsync(path, config, ct);
        return path;
    }

    public static string CreateTunInterfaceName(string prefix)
    {
        var normalized = string.IsNullOrWhiteSpace(prefix) ? "ProxyTun" : prefix.Trim();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var prefixLength = Math.Min(normalized.Length, 16 - suffix.Length - 1);
        return $"{normalized[..prefixLength]}-{suffix}";
    }

    private static ProxyServer? ResolveDefaultProxy(AppSettings settings)
    {
        return settings.ProxyServers.FirstOrDefault(p => p.IsEnabled && p.Id == settings.DefaultProxyServerId)
            ?? settings.ProxyServers.FirstOrDefault(p => p.IsEnabled);
    }

    private static JsonObject CreateDns()
    {
        return new JsonObject
        {
            ["servers"] = new JsonArray
            {
                new JsonObject
                {
                    ["tag"] = "remote",
                    ["address"] = "https://1.1.1.1/dns-query",
                    ["detour"] = "proxy-default"
                },
                new JsonObject
                {
                    ["tag"] = "local",
                    ["address"] = "223.5.5.5",
                    ["detour"] = "direct"
                }
            },
            ["rules"] = new JsonArray
            {
                new JsonObject
                {
                    ["outbound"] = "any",
                    ["server"] = "local"
                }
            },
            ["final"] = "remote",
            ["strategy"] = "prefer_ipv4"
        };
    }

    private static JsonObject CreateTunInbound(string tunInterfaceName)
    {
        return new JsonObject
        {
            ["type"] = "tun",
            ["tag"] = "tun-in",
            ["interface_name"] = tunInterfaceName,
            ["address"] = new JsonArray("172.19.0.1/30"),
            ["mtu"] = 9000,
            ["auto_route"] = true,
            ["strict_route"] = true,
            ["stack"] = "system",
            ["sniff"] = true,
            ["endpoint_independent_nat"] = false
        };
    }

    private static JsonArray CreateOutbounds(AppSettings settings, ProxyServer? defaultProxy)
    {
        var outbounds = new JsonArray();
        if (defaultProxy is not null)
        {
            outbounds.Add(CreateProxyOutbound(defaultProxy, "proxy-default"));
        }
        else
        {
            outbounds.Add(new JsonObject { ["type"] = "direct", ["tag"] = "proxy-default" });
        }

        foreach (var proxy in settings.ProxyServers.Where(p => p.IsEnabled && p.Id != defaultProxy?.Id))
        {
            outbounds.Add(CreateProxyOutbound(proxy, $"proxy-{proxy.Id:N}"));
        }

        outbounds.Add(new JsonObject { ["type"] = "direct", ["tag"] = "direct" });
        outbounds.Add(new JsonObject { ["type"] = "block", ["tag"] = "block" });
        outbounds.Add(new JsonObject { ["type"] = "dns", ["tag"] = "dns-out" });
        return outbounds;
    }

    private static JsonObject CreateProxyOutbound(ProxyServer proxy, string tag)
    {
        var outbound = new JsonObject
        {
            ["type"] = proxy.Protocol == ProxyProtocol.Socks5 ? "socks" : "http",
            ["tag"] = tag,
            ["server"] = proxy.Host,
            ["server_port"] = proxy.Port
        };

        if (proxy.Protocol == ProxyProtocol.Socks5)
        {
            outbound["version"] = "5";
        }
        else if (proxy.Protocol == ProxyProtocol.Https)
        {
            outbound["tls"] = new JsonObject
            {
                ["enabled"] = true,
                ["server_name"] = proxy.Host
            };
        }

        if (!string.IsNullOrWhiteSpace(proxy.Username))
        {
            outbound["username"] = proxy.Username;
        }

        if (!string.IsNullOrWhiteSpace(proxy.EncryptedPassword))
        {
            outbound["password"] = DpapiHelper.Decrypt(proxy.EncryptedPassword);
        }

        return outbound;
    }

    private static JsonObject CreateRoute(AppSettings settings)
    {
        var rules = new JsonArray
        {
            new JsonObject
            {
                ["protocol"] = "dns",
                ["outbound"] = "dns-out"
            },
            new JsonObject
            {
                ["network"] = "udp",
                ["port"] = 443,
                ["outbound"] = "block"
            }
        };

        if (settings.Mode == ProxyMode.Global)
        {
            foreach (var processName in settings.GlobalModeExclusions
                         .Where(name => !string.IsNullOrWhiteSpace(name))
                         .Select(name => name.Trim().ToLowerInvariant())
                         .Distinct())
            {
                rules.Add(new JsonObject
                {
                    ["process_name"] = new JsonArray(processName),
                    ["outbound"] = "direct"
                });
            }
        }
        else
        {
            foreach (var rule in settings.ProcessRules.Where(r => r.IsEnabled).OrderBy(r => r.Priority))
            {
                var routeRule = new JsonObject
                {
                    ["outbound"] = ResolveRuleOutbound(rule)
                };

                if (rule.TargetType == ProcessRuleTargetType.Directory && !string.IsNullOrWhiteSpace(rule.DirectoryPath))
                {
                    routeRule["process_path_regex"] = new JsonArray(CreateDirectoryRegex(rule.DirectoryPath));
                }
                else if (!string.IsNullOrWhiteSpace(rule.ProcessName))
                {
                    routeRule["process_name"] = new JsonArray(rule.ProcessName.Trim().ToLowerInvariant());
                }
                else
                {
                    continue;
                }

                rules.Add(routeRule);
            }
        }

        return new JsonObject
        {
            ["rules"] = rules,
            ["final"] = settings.Mode == ProxyMode.Global ? "proxy-default" : "direct",
            ["auto_detect_interface"] = true
        };
    }

    private static string CreateDirectoryRegex(string directoryPath)
    {
        var normalized = directoryPath.Trim().TrimEnd('\\', '/');
        return $"(?i)^{Regex.Escape(normalized)}[\\\\/].*";
    }

    private static string ResolveRuleOutbound(ProcessRule rule)
    {
        if (rule.IsCleanMode && rule.TargetType == ProcessRuleTargetType.Directory)
        {
            return "block";
        }

        return rule.Action switch
        {
            RuleAction.Direct => "direct",
            RuleAction.Block => "block",
            _ => rule.ProxyServerId is Guid id ? $"proxy-{id:N}" : "proxy-default"
        };
    }
}
