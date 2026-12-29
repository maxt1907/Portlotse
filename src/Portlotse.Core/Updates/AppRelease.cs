namespace Portlotse.Core.Updates;

/// <summary>A published release of Portlotse.</summary>
/// <param name="Version">Its version.</param>
/// <param name="Page">Its page with the release notes and all files.</param>
/// <param name="Setup">The installer, or <c>null</c> if the release has none.</param>
public sealed record AppRelease(ReleaseVersion Version, Uri Page, SetupFile? Setup);

/// <summary>The installer of a release.</summary>
/// <param name="FileName">Name of the file, as in the SHA256 file.</param>
/// <param name="Location">Where to download it.</param>
/// <param name="HashLocation">Where to download its SHA256 file.</param>
public sealed record SetupFile(string FileName, Uri Location, Uri HashLocation);
