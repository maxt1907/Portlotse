namespace Portlotse.Core.Prerequisites;

/// <summary>Installs or updates usbipd-win with winget.</summary>
public interface IWingetInstaller
{
    /// <summary>Whether winget can be started (<c>winget --version</c> succeeds).</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <c>winget install</c> (or <c>winget upgrade</c>) for usbipd-win in a visible window and waits for it.
    /// winget asks for elevation itself.
    /// </summary>
    Task<WingetResult> InstallUsbipdAsync(bool upgrade, CancellationToken cancellationToken);
}

/// <summary>Outcome of <see cref="IWingetInstaller.InstallUsbipdAsync"/>.</summary>
/// <param name="ExitCode">winget exit code; <c>-1</c> if it did not run to completion.</param>
/// <param name="StartFailed">winget could not be started.</param>
/// <param name="TimedOut">winget exceeded its timeout and was killed.</param>
public sealed record WingetResult(int ExitCode, bool StartFailed = false, bool TimedOut = false)
{
    public bool Succeeded => !StartFailed && !TimedOut && ExitCode == 0;
}
