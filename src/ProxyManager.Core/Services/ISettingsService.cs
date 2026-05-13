using ProxyManager.Core.Models;

namespace ProxyManager.Core.Services;

public interface ISettingsService
{
    AppSettings Current { get; }
    string SettingsPath { get; }
    Task LoadAsync(CancellationToken ct = default);
    Task SaveAsync(CancellationToken ct = default);
    event EventHandler? SettingsChanged;
}
