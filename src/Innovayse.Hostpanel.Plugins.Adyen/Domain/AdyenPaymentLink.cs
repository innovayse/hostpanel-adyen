namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// A payment link as the plugin understands it, free of any wire format.
/// </summary>
/// <param name="Id">The payment link id; the gateway order id of this plugin.</param>
/// <param name="Status">The link status word exactly as Adyen wrote it, for example <c>active</c>.</param>
/// <param name="Url">
/// The hosted payment page the payer is sent to, or <see langword="null"/> when Adyen named none.
/// </param>
/// <param name="Reference">
/// The merchant reference the link was created with, the order number of the host, or <see langword="null"/> when
/// missing.
/// </param>
/// <param name="CurrencyCode">
/// The alphabetic currency code of the link amount, or <see langword="null"/> when missing.
/// </param>
/// <param name="AmountMinor">
/// The link amount in minor units, or <see langword="null"/> when it is missing, is not a whole number that fits a
/// <see langword="long"/>, or is not above zero. It is never rounded or scaled.
/// </param>
/// <param name="UpdatedAt">
/// When the status of the link last changed, which for a completed link is when it was paid, or
/// <see langword="null"/> when Adyen gave none or it does not read as a date.
/// </param>
internal sealed record AdyenPaymentLink(
    string? Id,
    string? Status,
    string? Url,
    string? Reference,
    string? CurrencyCode,
    long? AmountMinor,
    DateTimeOffset? UpdatedAt = null)
{
    /// <summary>
    /// Tells whether this answer is for the link that was asked about. Every use of an answer checks it first, so an
    /// answer for another link is never paid, cancelled or refunded in the name of the one asked for.
    /// </summary>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <returns><see langword="true"/> when the answer carries exactly that id.</returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.Ordinal);
    }
}
