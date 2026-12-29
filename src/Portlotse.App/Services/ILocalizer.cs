using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Usbipd;

namespace Portlotse.App.Services;

/// <summary>Access to the localized strings in <c>Strings/*/Resources.resw</c> from code.</summary>
public interface ILocalizer
{
    /// <summary>Returns the string, or the key itself if it is missing (so gaps are visible).</summary>
    string GetString(string key);

    /// <summary>Formats the string with <see cref="CultureInfo.CurrentCulture"/>.</summary>
    string Format(string key, params object?[] args);
}

/// <summary><see cref="ILocalizer"/> backed by the Windows App SDK <see cref="ResourceLoader"/>.</summary>
public sealed class ResourceLocalizer : ILocalizer
{
    private readonly ResourceLoader _loader = new();

    /// <inheritdoc />
    public string GetString(string key)
    {
        var value = _loader.GetString(key);
        return string.IsNullOrEmpty(value) ? key : value;
    }

    /// <inheritdoc />
    public string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, GetString(key), args);
}

/// <summary>Localized texts for Core types.</summary>
public static class LocalizerExtensions
{
    /// <summary>Localized description of a usbipd failure; unknown errors show the raw usbipd text.</summary>
    public static string Describe(this ILocalizer localizer, UsbipdError error)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(error);
        if (error.Kind == UsbipdErrorKind.Unknown)
        {
            return localizer.Format("UsbipdError_Unknown", error.Message);
        }

        var key = "UsbipdError_" + error.Kind;
        var text = localizer.GetString(key);
        return string.Equals(text, key, StringComparison.Ordinal) ? error.Message : text;
    }

    /// <summary>Localized device state.</summary>
    public static string Describe(this ILocalizer localizer, UsbDeviceState state)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer.GetString("DeviceState_" + state);
    }

    /// <summary>What an auto-attach rule is doing.</summary>
    /// <param name="localizer">The localizer.</param>
    /// <param name="state">State of the rule.</param>
    /// <param name="isPaused">Auto-attach is paused for all rules.</param>
    public static string Describe(this ILocalizer localizer, AutoAttachState state, bool isPaused)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(state);
        if (state.Error is { } error)
        {
            return localizer.Format("AutoAttachError_" + state.Status, localizer.Describe(error));
        }

        return state.Status == AutoAttachStatus.Inactive && isPaused
            ? localizer.GetString("AutoAttach_AllPaused")
            : localizer.GetString("AutoAttachStatus_" + state.Status);
    }

    /// <summary>What a rule recognizes its device by.</summary>
    public static string DescribeIdentity(this ILocalizer localizer, AutoAttachRule rule)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(rule);
        var id = rule.MatchType == RuleMatchType.SerialNumber
            ? localizer.Format("Rule_Serial", rule.Serial)
            : localizer.Format("Rule_InstanceId", rule.InstanceId);
        return $"{rule.VidPid} · {id}";
    }
}
