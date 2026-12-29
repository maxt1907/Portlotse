using Windows.Win32;
using Windows.Win32.Foundation;

namespace Portlotse.Windows.Shell;

/// <summary>Language of the texts Windows and WinUI bring along, e.g. "On"/"Off" of a switch.</summary>
public static class ProcessLanguage
{
    /// <summary>
    /// Sets the language for this process instead of the Windows display language. Texts already loaded do not change.
    /// </summary>
    /// <param name="language">BCP 47 tag, e.g. <c>de-DE</c>.</param>
    /// <returns><see langword="false"/> if Windows did not accept the language.</returns>
    public static unsafe bool Set(string language)
    {
        // A list of strings, ended by an empty one; .NET adds the second null character.
        fixed (char* languages = language + '\0')
        {
            uint count = 0;
            return PInvoke.SetProcessPreferredUILanguages(PInvoke.MUI_LANGUAGE_NAME, new PCZZWSTR(languages), &count) && count == 1;
        }
    }
}
