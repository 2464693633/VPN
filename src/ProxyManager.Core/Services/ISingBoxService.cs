using ProxyManager.Core.Models;

namespace ProxyManager.Core.Services;

public interface ISingBoxService
{
    SingBoxStatus Status { get; }
    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
    Task RestartAsync(CancellationToken ct = default);
    Task ApplyConfigAsync(AppSettings settings, CancellationToken ct = default);
}
