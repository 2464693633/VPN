using System.Diagnostics;
using System.IO;

namespace ProxyManager.Core.Services;

public sealed class AutoStartService : IAutoStartService
{
    private const string TaskName = "ProxyManager";

    public Task<bool> IsEnabledAsync(CancellationToken ct = default)
    {
        return Task.FromResult(QueryTask());
    }

    public async Task SetEnabledAsync(bool enabled, string executablePath, CancellationToken ct = default)
    {
        if (!enabled)
        {
            await RunSchtasksAsync($"/Delete /TN \"{TaskName}\" /F", ct, ignoreErrors: true);
            return;
        }

        ValidateExecutablePath(executablePath);
        var action = $"\\\"{executablePath}\\\"";
        await RunSchtasksAsync($"/Create /TN \"{TaskName}\" /TR \"{action}\" /SC ONLOGON /RL HIGHEST /F", ct);
    }

    private static void ValidateExecutablePath(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            throw new ArgumentException("Executable path is required.", nameof(executablePath));
        }

        if (executablePath.Contains('"') || executablePath.Any(char.IsControl))
        {
            throw new ArgumentException("Executable path contains unsupported characters.", nameof(executablePath));
        }

        if (!Path.IsPathFullyQualified(executablePath) || !File.Exists(executablePath))
        {
            throw new ArgumentException("Executable path must be an existing absolute path.", nameof(executablePath));
        }
    }

    private static bool QueryTask()
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "schtasks.exe",
            Arguments = $"/Query /TN \"{TaskName}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });

        if (process is null)
        {
            throw new InvalidOperationException("Failed to start schtasks.exe.");
        }

        process.WaitForExit();
        return process.ExitCode == 0;
    }

    private static async Task RunSchtasksAsync(string arguments, CancellationToken ct, bool ignoreErrors = false)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "schtasks.exe",
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        }) ?? throw new InvalidOperationException("Failed to start schtasks.exe.");

        await process.WaitForExitAsync(ct);
        if (!ignoreErrors && process.ExitCode != 0)
        {
            var error = await process.StandardError.ReadToEndAsync(ct);
            throw new InvalidOperationException($"schtasks.exe failed: {error}");
        }
    }
}
