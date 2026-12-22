using System.Diagnostics.CodeAnalysis;

namespace Portlotse.Core.Updates;

/// <summary>
/// A version of Portlotse. Only what the update check needs from SemVer: releases never have a pre-release label, so two
/// labels are never compared with each other.
/// </summary>
/// <param name="Number">Major, minor and patch.</param>
/// <param name="IsPrerelease">Has a label, e.g. <c>0.1.1-nightly.123</c>, and therefore comes before the release.</param>
public sealed record ReleaseVersion(Version Number, bool IsPrerelease)
{
    /// <summary>Parses <c>1.2.3</c>, <c>v1.2.3</c> or <c>1.2.3-label+commit</c>.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out ReleaseVersion? version)
    {
        version = null;
        var value = (text ?? string.Empty).Split('+')[0];
        if (value.StartsWith('v'))
        {
            value = value[1..];
        }

        var parts = value.Split('-', 2);
        if (parts[0].Count(c => c == '.') != 2
            || !parts[0].All(c => char.IsAsciiDigit(c) || c == '.')
            || !Version.TryParse(parts[0], out var number))
        {
            return false;
        }

        version = new ReleaseVersion(number, parts.Length > 1);
        return true;
    }

    public bool IsNewerThan(ReleaseVersion other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var order = Number.CompareTo(other.Number);
        return order > 0 || (order == 0 && !IsPrerelease && other.IsPrerelease);
    }

    /// <summary>The number without <c>v</c> and label, as in the file names of a release.</summary>
    public override string ToString() => Number.ToString(3);
}
