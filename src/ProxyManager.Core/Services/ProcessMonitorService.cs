using System.ComponentModel;
using System.Diagnostics;

namespace ProxyManager.Core.Services;

public sealed class ProcessMonitorService : IProcessMonitorService
{
    public IReadOnlyList<string> GetRunningProcessNames()
    {
        return Process.GetProcesses()
            .Select(p =>
            {
                try
                {
                    return p.ProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                        ? p.ProcessName.ToLowerInvariant()
                        : $"{p.ProcessName}.exe".ToLowerInvariant();
                }
                catch (InvalidOperationException)
                {
                    return null;
                }
                catch (Win32Exception)
                {
                    return null;
                }
            })
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray()!;
    }
}
