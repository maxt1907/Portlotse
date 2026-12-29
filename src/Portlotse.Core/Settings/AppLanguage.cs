namespace Portlotse.Core.Settings;

/// <summary>Language of the user interface.</summary>
public enum AppLanguage
{
    /// <summary>German if Windows is displayed in German, otherwise English.</summary>
    System,

    English,

    German,
}

/// <summary>Maps the language setting to one of the languages the app is translated into.</summary>
public static class LanguageResolver
{
    public const string English = "en-US";
    public const string German = "de-DE";

    /// <param name="setting">The setting.</param>
    /// <param name="displayLanguage">Windows display language as a BCP 47 tag, e.g. <c>de-AT</c>.</param>
    public static string Resolve(AppLanguage setting, string? displayLanguage) => setting switch
    {
        AppLanguage.English => English,
        AppLanguage.German => German,
        _ => IsGerman(displayLanguage) ? German : English,
    };

    private static bool IsGerman(string? language) =>
        string.Equals(language?.Split('-', 2)[0], "de", StringComparison.OrdinalIgnoreCase);
}
