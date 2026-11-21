namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The payer's name as Adyen takes it: a first and a last name, both required when a name is sent at all.
/// </summary>
/// <param name="FirstName">The first name.</param>
/// <param name="LastName">The last name.</param>
internal sealed record AdyenShopperName(string FirstName, string LastName)
{
    /// <summary>The most characters Adyen accepts in either name.</summary>
    public const int MaxLength = 80;

    /// <summary>
    /// Splits the full name the host sends. The first word is the first name and the rest is the last name.
    /// </summary>
    /// <param name="fullName">The full name, or <see langword="null"/>.</param>
    /// <returns>
    /// The two names, or <see langword="null"/> when the text is blank or is a single word: Adyen refuses a name without
    /// a last name and the plugin never invents one, so such a payer is sent without a name.
    /// </returns>
    public static AdyenShopperName? From(string? fullName)
    {
        var words = (fullName ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length < 2
            ? null
            : new AdyenShopperName(
                AdyenText.Truncate(words[0], MaxLength),
                AdyenText.Truncate(string.Join(' ', words[1..]), MaxLength));
    }
}
