namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The currencies this plugin charges in. Adyen takes an amount as a whole number of the currency's minor units and the
/// host does the same, so no scaling happens anywhere and an amount can neither be rounded nor overflow. That only
/// holds where Adyen and the host count the same minor units, which is why the list holds the currencies whose Adyen
/// minor unit is the ISO 4217 one and leaves out those Adyen counts differently.
/// </summary>
internal static class AdyenCurrencies
{
    /// <summary>
    /// The currencies the plugin offers, with their ISO 4217 numeric codes.
    /// </summary>
    private static readonly AdyenCurrency[] Supported =
    [
        new("AUD", "036"),
        new("BGN", "975"),
        new("BRL", "986"),
        new("CAD", "124"),
        new("CHF", "756"),
        new("CNY", "156"),
        new("CZK", "203"),
        new("DKK", "208"),
        new("EUR", "978"),
        new("GBP", "826"),
        new("HKD", "344"),
        new("HUF", "348"),
        new("ILS", "376"),
        new("JPY", "392"),
        new("MXN", "484"),
        new("NOK", "578"),
        new("NZD", "554"),
        new("PLN", "985"),
        new("RON", "946"),
        new("SEK", "752"),
        new("SGD", "702"),
        new("THB", "764"),
        new("USD", "840"),
        new("ZAR", "710"),
    ];

    /// <summary>
    /// Finds a currency by its alphabetic code.
    /// </summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when this plugin does not charge in it.</returns>
    public static AdyenCurrency? FromAlpha(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }
}
