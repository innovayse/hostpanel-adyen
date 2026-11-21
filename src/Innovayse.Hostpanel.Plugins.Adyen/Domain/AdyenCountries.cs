namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// Prepares the payer's country for Adyen's <c>countryCode</c>, which decides the payment methods the page offers.
/// </summary>
internal static class AdyenCountries
{
    /// <summary>
    /// Reads a country code.
    /// </summary>
    /// <param name="country">The code the host sent, or <see langword="null"/>.</param>
    /// <returns>
    /// The two letters in upper case, or <see langword="null"/> when the text is anything other than two ASCII letters,
    /// so a malformed value never makes Adyen refuse the link.
    /// </returns>
    public static string? Normalize(string? country)
    {
        var code = country?.Trim();
        return code is { Length: 2 } && code.All(char.IsAsciiLetter) ? code.ToUpperInvariant() : null;
    }
}
