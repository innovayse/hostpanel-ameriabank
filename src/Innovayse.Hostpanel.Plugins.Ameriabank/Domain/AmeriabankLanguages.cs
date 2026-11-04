namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>Maps the host's ISO 639-1 language to the <c>lang</c> value of the vPOS payment page.</summary>
internal static class AmeriabankLanguages
{
    /// <summary>Armenian, the page language when the host names none. The page calls it <c>am</c>, not <c>hy</c>.</summary>
    public const string Armenian = "am";

    /// <summary>Russian.</summary>
    public const string Russian = "ru";

    /// <summary>English, also the fallback for a language the page does not offer.</summary>
    public const string English = "en";

    /// <summary>Maps a language code to the page's.</summary>
    /// <param name="iso6391">The host's language, or <see langword="null"/> for the plugin default.</param>
    /// <returns>One of <see cref="Armenian"/>, <see cref="Russian"/> or <see cref="English"/>.</returns>
    public static string ToPageLanguage(string? iso6391)
    {
        if (string.IsNullOrWhiteSpace(iso6391))
        {
            return Armenian;
        }

        return iso6391.Trim().ToLowerInvariant() switch
        {
            "hy" or "am" => Armenian,
            "ru" => Russian,
            _ => English,
        };
    }
}
