namespace ProxyManager.Core.Services;

public interface IAutoStartService
{
    Task<bool> IsEnabledAsync(CancellationToken ct = default);
    Task SetEnabledAsync(bool enabled, string executablePath, CancellationToken ct = default);
}
