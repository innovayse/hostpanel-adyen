namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// Maps the host's two-letter payment page language to the shopper locale Adyen's payment link page accepts.
/// </summary>
internal static class AdyenLocales
{
    /// <summary>
    /// The locales offered for the payment link page, by two-letter language.
    /// </summary>
    private static readonly Dictionary<string, string> ByLanguage = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cs"] = "cs-CZ",
        ["da"] = "da-DK",
        ["de"] = "de-DE",
        ["en"] = "en-US",
        ["es"] = "es-ES",
        ["fi"] = "fi-FI",
        ["fr"] = "fr-FR",
        ["it"] = "it-IT",
        ["nb"] = "no-NO",
        ["nl"] = "nl-NL",
        ["no"] = "no-NO",
        ["pl"] = "pl-PL",
        ["pt"] = "pt-PT",
        ["sv"] = "sv-SE",
    };

    /// <summary>
    /// Resolves a language to a shopper locale.
    /// </summary>
    /// <param name="language">
    /// The two-letter language of the payment instruction; may be <see langword="null"/>.
    /// </param>
    /// <returns>
    /// The locale, or <see langword="null"/> when none is offered for the language (the page then uses Adyen's
    /// default).
    /// </returns>
    public static string? Resolve(string? language)
    {
        return language is not null && ByLanguage.TryGetValue(language, out var locale) ? locale : null;
    }
}
