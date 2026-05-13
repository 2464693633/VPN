using ProxyManager.Core.Models;

namespace ProxyManager.Core.Services;

public interface ISingBoxApiClient
{
    Task<string> GetVersionAsync(CancellationToken ct = default);
    Task<ConnectionsResponse> GetConnectionsAsync(CancellationToken ct = default);
    Task CloseAllConnectionsAsync(CancellationToken ct = default);
    IAsyncEnumerable<TrafficInfo> StreamTrafficAsync(CancellationToken ct = default);
}
