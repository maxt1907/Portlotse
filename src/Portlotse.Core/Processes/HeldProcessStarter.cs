using System.ComponentModel;
using System.Diagnostics;

namespace Portlotse.Core.Processes;

/// <summary><see cref="IHeldProcessStarter"/> based on <see cref="Process"/>.</summary>
public sealed class HeldProcessStarter : IHeldProcessStarter
{
    /// <inheritdoc />
    public IHeldProcess Start(string fileName, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
            },
        };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            process.Dispose();
            throw new ProcessStartException($"Failed to start '{fileName}': {ex.Message}", ex) { FileName = fileName };
        }

        return new HeldProcess(process);
    }

    private sealed class HeldProcess(Process process) : IHeldProcess
    {
        public bool HasExited => process.HasExited;

        public void Dispose()
        {
            try
            {
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The process is gone already.
            }

            process.Dispose();
        }
    }
}
