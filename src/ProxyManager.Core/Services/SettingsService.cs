using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO;
using ProxyManager.Core.Models;

namespace ProxyManager.Core.Services;

public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public AppSettings Current { get; private set; } = new();
    public string SettingsPath { get; }
    public event EventHandler? SettingsChanged;

    public SettingsService()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProxyManager");
        SettingsPath = Path.Combine(root, "settings.json");
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(SettingsPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            await SaveAsync(ct);
            return;
        }

        await using var stream = File.OpenRead(SettingsPath);
        Current = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, ct) ?? new AppSettings();
        if (string.IsNullOrWhiteSpace(Current.ClashApiSecret))
        {
            Current.ClashApiSecret = AppSettings.GenerateSecret();
            await SaveAsync(ct);
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var tempPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, Current, JsonOptions, ct);
            }

            File.Move(tempPath, SettingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
}
