using System.Diagnostics;
using System.Net;
using System.Net.Http;
using ProxyManager.Core.Models;
using ProxyManager.Core.Security;

namespace ProxyManager.Core.Services;

public sealed class ProxyTestService : IProxyTestService
{
    private static readonly Uri TestUri = new("https://api.ipify.org");

    public async Task<ProxyTestResult> TestAsync(ProxyServer proxy, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

            using var handler = new HttpClientHandler
            {
                Proxy = CreateWebProxy(proxy),
                UseProxy = true
            };

            using var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(10)
            };

            using var response = await client.GetAsync(TestUri, timeoutCts.Token);
            stopwatch.Stop();
            if (!response.IsSuccessStatusCode)
            {
                return new ProxyTestResult
                {
                    IsSuccess = false,
                    Elapsed = stopwatch.Elapsed,
                    Message = $"测试失败：HTTP {(int)response.StatusCode}"
                };
            }

            var ip = (await response.Content.ReadAsStringAsync(timeoutCts.Token)).Trim();
            return new ProxyTestResult
            {
                IsSuccess = true,
                Elapsed = stopwatch.Elapsed,
                ExitIp = ip,
                Message = $"连接成功，出口 IP：{ip}，耗时 {stopwatch.ElapsedMilliseconds} ms"
            };
        }
        catch (OperationCanceledException)
        {
            stopwatch.Stop();
            return new ProxyTestResult
            {
                IsSuccess = false,
                Elapsed = stopwatch.Elapsed,
                Message = "测试超时：10 秒内没有收到响应"
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new ProxyTestResult
            {
                IsSuccess = false,
                Elapsed = stopwatch.Elapsed,
                Message = $"测试失败：{ex.Message}"
            };
        }
    }

    private static WebProxy CreateWebProxy(ProxyServer proxy)
    {
        var scheme = proxy.Protocol switch
        {
            ProxyProtocol.Http => "http",
            ProxyProtocol.Https => "https",
            ProxyProtocol.Socks5 => "socks5",
            _ => throw new ArgumentOutOfRangeException(nameof(proxy), proxy.Protocol, "Unsupported proxy protocol.")
        };

        var webProxy = new WebProxy(new Uri($"{scheme}://{proxy.Host}:{proxy.Port}"));
        if (!string.IsNullOrWhiteSpace(proxy.Username))
        {
            webProxy.Credentials = new NetworkCredential(
                proxy.Username,
                string.IsNullOrWhiteSpace(proxy.EncryptedPassword) ? "" : DpapiHelper.Decrypt(proxy.EncryptedPassword));
        }

        return webProxy;
    }
}
