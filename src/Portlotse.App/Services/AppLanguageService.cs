using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Windows.Globalization;
using Portlotse.Core.Settings;
using Portlotse.Windows.Shell;

namespace Portlotse.App.Services;

/// <summary>
/// Applies the language setting. Resources are loaded in one language per process, so a change needs a restart.
/// </summary>
public sealed partial class AppLanguageService(SettingsService settings, ILogger<AppLanguageService> logger)
{
    // .NET takes this from the preferred UI languages of the user, i.e. the Windows display language.
    private readonly string _displayLanguage = CultureInfo.CurrentUICulture.Name;
    private string? _applied;

    /// <summary>The setting leads to another language than the one in use.</summary>
    public bool IsRestartRequired => _applied is not null && Resolve() != _applied;

    /// <summary>Call once, before anything loads resources.</summary>
    public void Apply()
    {
        _applied = Resolve();

        // Always set: Windows would otherwise pick German for e.g. a French display language if German is second in the list.
        // The override is not persisted for unpackaged apps.
        ApplicationLanguages.PrimaryLanguageOverride = _applied;

        // The controls' own texts ("On"/"Off", tooltips) follow the Windows display language, not the override.
        if (!ProcessLanguage.Set(_applied))
        {
            LogControlLanguageFailed(_applied);
        }

        LogApplied(_applied, settings.Current.Language, _displayLanguage);
    }

    private string Resolve() => LanguageResolver.Resolve(settings.Current.Language, _displayLanguage);

    [LoggerMessage(Level = LogLevel.Information, Message = "Language: {Language} (setting {Setting}, Windows display language {DisplayLanguage})")]
    private partial void LogApplied(string language, AppLanguage setting, string displayLanguage);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The language of the built-in control texts could not be set to {Language}")]
    private partial void LogControlLanguageFailed(string language);
}
