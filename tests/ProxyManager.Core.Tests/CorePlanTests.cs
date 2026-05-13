using System.Text.Json.Nodes;
using ProxyManager.Core.Models;
using ProxyManager.Core.Security;
using ProxyManager.Core.Services;

namespace ProxyManager.Core.Tests;

public sealed class CorePlanTests
{
    [Fact]
    public void ProxyServerParse_KeepsColonInsidePassword()
    {
        var proxy = ProxyServer.Parse("direct.miyaip.online:8001:user:pass:with:colon", ProxyProtocol.Socks5);

        Assert.Equal("direct.miyaip.online", proxy.Host);
        Assert.Equal(8001, proxy.Port);
        Assert.Equal("user", proxy.Username);
        Assert.Equal("pass:with:colon", DpapiHelper.Decrypt(proxy.EncryptedPassword!));
    }

    [Fact]
    public void DpapiHelper_RoundTripsCurrentUserSecret()
    {
        var cipher = DpapiHelper.Encrypt("secret-value");

        Assert.NotEqual("secret-value", cipher);
        Assert.Equal("secret-value", DpapiHelper.Decrypt(cipher));
    }

    [Fact]
    public void ConfigBuilder_UsesSingBoxV110TunDnsAndSnakeCase()
    {
        var settings = CreateSettings();
        var json = new SingBoxConfigBuilder().Build(settings, Path.GetTempPath(), "ProxyTun-test");
        var root = JsonNode.Parse(json)!;

        Assert.NotNull(root["dns"]);
        Assert.NotNull(root["inbounds"]![0]!["address"]);
        Assert.Single(root["inbounds"]![0]!["address"]!.AsArray());
        Assert.Equal("172.19.0.1/30", root["inbounds"]![0]!["address"]![0]!.GetValue<string>());
        Assert.Null(root["inbounds"]![0]!["inet4_address"]);
        Assert.Equal("ProxyTun-test", root["inbounds"]![0]!["interface_name"]!.GetValue<string>());
        Assert.Equal("127.0.0.1:9090", root["experimental"]!["clash_api"]!["external_controller"]!.GetValue<string>());
    }

    [Fact]
    public void ConfigBuilder_UsesRandomTunInterfaceName()
    {
        var first = SingBoxConfigBuilder.CreateTunInterfaceName("ProxyTun");
        var second = SingBoxConfigBuilder.CreateTunInterfaceName("ProxyTun");
        var longName = SingBoxConfigBuilder.CreateTunInterfaceName("VeryLongProxyTunName");

        Assert.StartsWith("ProxyTu-", first);
        Assert.StartsWith("ProxyTu-", second);
        Assert.NotEqual(first, second);
        Assert.Equal(16, first.Length);
        Assert.Equal(16, longName.Length);
    }

    [Fact]
    public void ConfigBuilder_WritesRulesByPriorityAndLowercaseProcessName()
    {
        var settings = CreateSettings();
        settings.ProcessRules =
        [
            new ProcessRule { ProcessName = "Explorer.exe", Action = RuleAction.Direct, Priority = 20 },
            new ProcessRule { ProcessName = "Chrome.exe", Action = RuleAction.Proxy, Priority = 10 },
            new ProcessRule { ProcessName = "Bad.exe", Action = RuleAction.Block, Priority = 30 }
        ];

        var json = new SingBoxConfigBuilder().Build(settings, Path.GetTempPath(), "ProxyTun-test");
        var root = JsonNode.Parse(json)!;
        var rules = root["route"]!["rules"]!.AsArray();

        Assert.Equal("dns-out", rules[0]!["outbound"]!.GetValue<string>());
        Assert.Equal("udp", rules[1]!["network"]!.GetValue<string>());
        Assert.Equal(443, rules[1]!["port"]!.GetValue<int>());
        Assert.Equal("block", rules[1]!["outbound"]!.GetValue<string>());
        Assert.Equal("chrome.exe", rules[2]!["process_name"]![0]!.GetValue<string>());
        Assert.Equal("proxy-default", rules[2]!["outbound"]!.GetValue<string>());
        Assert.Equal("explorer.exe", rules[3]!["process_name"]![0]!.GetValue<string>());
        Assert.Equal("direct", rules[3]!["outbound"]!.GetValue<string>());
        Assert.Equal("bad.exe", rules[4]!["process_name"]![0]!.GetValue<string>());
        Assert.Equal("block", rules[4]!["outbound"]!.GetValue<string>());
    }

    [Fact]
    public void ConfigBuilder_WritesDirectoryRuleAsProcessPathRegex()
    {
        var settings = CreateSettings();
        settings.ProcessRules =
        [
            new ProcessRule
            {
                TargetType = ProcessRuleTargetType.Directory,
                ProcessName = "Codex",
                DirectoryPath = @"C:\Users\Administrator\AppData\Local\Programs\Codex",
                Action = RuleAction.Proxy,
                Priority = 1
            }
        ];

        var json = new SingBoxConfigBuilder().Build(settings, Path.GetTempPath(), "ProxyTun-test");
        var root = JsonNode.Parse(json)!;
        var rule = root["route"]!["rules"]!.AsArray()[2]!;

        Assert.NotNull(rule["process_path_regex"]);
        Assert.Null(rule["process_name"]);
        Assert.Contains("Programs", rule["process_path_regex"]![0]!.GetValue<string>());
    }

    [Fact]
    public void ConfigBuilder_CleanDirectoryRuleBlocksUnmatchedProcessesAfterAllowRules()
    {
        var settings = CreateSettings();
        settings.ProcessRules =
        [
            new ProcessRule
            {
                TargetType = ProcessRuleTargetType.ProcessName,
                ProcessName = "chrome.exe",
                Action = RuleAction.Proxy,
                Priority = 1
            },
            new ProcessRule
            {
                TargetType = ProcessRuleTargetType.Directory,
                ProcessName = "BusinessBrowser",
                DirectoryPath = @"D:\BusinessBrowser",
                Action = RuleAction.Proxy,
                IsCleanMode = true,
                Priority = 2
            }
        ];

        var json = new SingBoxConfigBuilder().Build(settings, Path.GetTempPath(), "ProxyTun-test");
        var root = JsonNode.Parse(json)!;
        var rules = root["route"]!["rules"]!.AsArray();

        Assert.Equal("chrome.exe", rules[2]!["process_name"]![0]!.GetValue<string>());
        Assert.Equal("proxy-default", rules[2]!["outbound"]!.GetValue<string>());
        Assert.NotNull(rules[3]!["process_path_regex"]);
        Assert.Equal("block", rules[3]!["outbound"]!.GetValue<string>());
    }

    [Fact]
    public void ConfigBuilder_GlobalModeWritesDirectExclusions()
    {
        var settings = CreateSettings();
        settings.Mode = ProxyMode.Global;
        settings.GlobalModeExclusions = ["Explorer.exe", "svchost.exe"];

        var json = new SingBoxConfigBuilder().Build(settings, Path.GetTempPath(), "ProxyTun");
        var root = JsonNode.Parse(json)!;
        var rules = root["route"]!["rules"]!.AsArray();

        Assert.Equal("proxy-default", root["route"]!["final"]!.GetValue<string>());
        Assert.Equal("udp", rules[1]!["network"]!.GetValue<string>());
        Assert.Equal("block", rules[1]!["outbound"]!.GetValue<string>());
        Assert.Equal("explorer.exe", rules[2]!["process_name"]![0]!.GetValue<string>());
        Assert.Equal("direct", rules[2]!["outbound"]!.GetValue<string>());
        Assert.Equal("svchost.exe", rules[3]!["process_name"]![0]!.GetValue<string>());
        Assert.Equal("direct", rules[3]!["outbound"]!.GetValue<string>());
    }

    [Fact]
    public void ConfigBuilder_HttpsProxyEnablesTls()
    {
        var proxy = ProxyServer.Parse("proxy.example.com:8443:user:pass", ProxyProtocol.Https);
        var settings = new AppSettings
        {
            ProxyServers = [proxy],
            DefaultProxyServerId = proxy.Id,
            Mode = ProxyMode.Rule,
            ClashApiSecret = AppSettings.GenerateSecret()
        };

        var json = new SingBoxConfigBuilder().Build(settings, Path.GetTempPath(), "ProxyTun");
        var root = JsonNode.Parse(json)!;
        var outbound = root["outbounds"]![0]!;

        Assert.Equal("http", outbound["type"]!.GetValue<string>());
        Assert.True(outbound["tls"]!["enabled"]!.GetValue<bool>());
        Assert.Equal("proxy.example.com", outbound["tls"]!["server_name"]!.GetValue<string>());
    }

    private static AppSettings CreateSettings()
    {
        var proxy = ProxyServer.Parse("direct.miyaip.online:8001:dwrqdawsa:iumirmitomru", ProxyProtocol.Socks5);
        return new AppSettings
        {
            ProxyServers = [proxy],
            DefaultProxyServerId = proxy.Id,
            Mode = ProxyMode.Rule,
            ClashApiSecret = AppSettings.GenerateSecret()
        };
    }
}
