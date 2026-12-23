namespace Portlotse.Core.Wsl;

/// <summary>
/// Whether WSL is usable on this computer and which distributions are running.
/// </summary>
/// <param name="IsInstalled"><c>wsl.exe</c> exists and <c>wsl --status</c> succeeded.</param>
/// <param name="InstalledDistributions">Names from <c>wsl --list --quiet</c>; empty if none or unknown.</param>
/// <param name="RunningDistributions">Running WSL 2 distributions. An attached device is available in all of them, because they share one kernel.</param>
public sealed record WslStatus(
    bool IsInstalled,
    IReadOnlyList<string> InstalledDistributions,
    IReadOnlyList<string> RunningDistributions)
{
    public static WslStatus NotInstalled { get; } = new(false, [], []);

    /// <summary>At least one distribution is installed.</summary>
    public bool IsDistributionInstalled => InstalledDistributions.Count > 0;

    /// <summary>At least one WSL 2 distribution is running.</summary>
    public bool IsDistributionRunning => RunningDistributions.Count > 0;

    /// <summary>A distribution is installed, but no WSL 2 distribution is running.</summary>
    public bool CanStart => IsInstalled && IsDistributionInstalled && !IsDistributionRunning;
}
