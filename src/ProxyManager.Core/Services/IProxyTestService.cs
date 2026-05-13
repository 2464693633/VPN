using ProxyManager.Core.Models;

namespace ProxyManager.Core.Services;

public interface IProxyTestService
{
    Task<ProxyTestResult> TestAsync(ProxyServer proxy, CancellationToken ct = default);
}
