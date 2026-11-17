using System.Globalization;

namespace Marstek.Tray.Localization;

internal sealed record UiLanguage(string Code, string NativeName, Strings Strings);

/// <summary>
/// The current interface language. Switching takes effect immediately:
/// the window and the tray icon listen to <see cref="Changed"/>.
/// </summary>
internal static class Localizer
{
    /// <summary>Available languages. To add one, translate <see cref="English"/> and list it here.</summary>
    public static IReadOnlyList<UiLanguage> All { get; } =
    [
        new("en", "English", English.Strings),
        new("uk", "Українська", Ukrainian.Strings),
    ];

    public static UiLanguage Current { get; private set; } = Resolve(null);

    /// <summary>Texts in the current language.</summary>
    public static Strings Text => Current.Strings;

    /// <summary>Raised on the UI thread after the language changes.</summary>
    public static event Action? Changed;

    /// <summary>Switches the language; null or an unknown code means "same as Windows".</summary>
    public static void Set(string? code)
    {
        var next = Resolve(code);
        if (next == Current) return;
        Current = next;
        Changed?.Invoke();
    }

    /// <summary>The language for a code, falling back to the Windows display language, then English.</summary>
    public static UiLanguage Resolve(string? code) =>
        Find(code) ?? Find(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? All[0];

    private static UiLanguage? Find(string? code) =>
        All.FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase));
}
