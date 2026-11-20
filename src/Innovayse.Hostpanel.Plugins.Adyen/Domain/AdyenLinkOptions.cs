using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The choices the administrator makes for every payment link the plugin creates, read from the settings and already
/// cleaned to what Adyen accepts, so a bad setting never turns into a refused link.
/// </summary>
/// <param name="ExpiresAt">When the link stops working, or <see langword="null"/> to keep Adyen's own default of 24 hours.</param>
/// <param name="AllowedPaymentMethods">The payment method types the page offers and no others; empty for every method enabled on the account.</param>
/// <param name="BlockedPaymentMethods">The payment method types the page never offers; empty for none.</param>
internal sealed record AdyenLinkOptions(
    DateTimeOffset? ExpiresAt,
    IReadOnlyList<string> AllowedPaymentMethods,
    IReadOnlyList<string> BlockedPaymentMethods)
{
    /// <summary>The fewest days a link may stay open.</summary>
    public const int MinExpiryDays = 1;

    /// <summary>The most days a link may stay open: Adyen refuses an expiry more than 70 days after the creation, and the expiry falls at the end of a day.</summary>
    public const int MaxExpiryDays = 69;

    /// <summary>The longest payment method type Adyen names.</summary>
    private const int MaxMethodLength = 50;

    /// <summary>The most payment method types one list may hold.</summary>
    private const int MaxMethods = 50;

    /// <summary>Gets the options of an instance whose settings are all blank.</summary>
    public static AdyenLinkOptions Default { get; } = new(null, [], []);

    /// <summary>Reads the options out of the raw setting values.</summary>
    /// <param name="expiryDays">The <c>link_expiry_days</c> setting; a whole number from 1 to 69, anything else keeps Adyen's default.</param>
    /// <param name="allowedMethods">The <c>allowed_payment_methods</c> setting: types separated by commas, or <see langword="null"/>.</param>
    /// <param name="blockedMethods">The <c>blocked_payment_methods</c> setting: types separated by commas, or <see langword="null"/>.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The options, with every value cleaned to what Adyen accepts.</returns>
    public static AdyenLinkOptions FromSettings(string? expiryDays, string? allowedMethods, string? blockedMethods, DateTimeOffset now)
    {
        return new AdyenLinkOptions(ExpiryFor(expiryDays, now), Methods(allowedMethods), Methods(blockedMethods));
    }

    /// <summary>Works out when a link expires.</summary>
    /// <param name="expiryDays">The raw setting.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>
    /// The end of the day that many days ahead in UTC, or <see langword="null"/> when the setting is blank or not a whole
    /// number in range. The end of a day, not an exact moment, keeps a retried creation inside one day word for word the
    /// same, so Adyen answers it with the first link.
    /// </returns>
    private static DateTimeOffset? ExpiryFor(string? expiryDays, DateTimeOffset now)
    {
        if (!int.TryParse(expiryDays?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var days)
            || days is < MinExpiryDays or > MaxExpiryDays)
        {
            return null;
        }

        var today = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        return today.AddDays(days + 1);
    }

    /// <summary>Reads a list of payment method types.</summary>
    /// <param name="raw">The raw setting.</param>
    /// <returns>The distinct, lower case types of plain letters, digits, underscores, dots and dashes, in order; the rest is dropped.</returns>
    private static string[] Methods(string? raw)
    {
        return (raw ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(method => method.ToLowerInvariant())
            .Where(method => method.Length <= MaxMethodLength && method.All(IsMethodCharacter))
            .Distinct(StringComparer.Ordinal)
            .Take(MaxMethods)
            .ToArray();
    }

    /// <summary>Tells whether a character may appear in a payment method type.</summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for a lower case ASCII letter, a digit, an underscore, a dot or a dash.</returns>
    private static bool IsMethodCharacter(char character)
    {
        return char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '_' or '.' or '-';
    }
}
