using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// One notification item of an Adyen webhook, free of any wire format. Every text is exactly as Adyen wrote it, because
/// the signature is computed over it.
/// </summary>
/// <param name="Live">
/// <see langword="true"/> for a live notification, <see langword="false"/> for a test one, <see langword="null"/> when
/// missing.
/// </param>
/// <param name="PspReference">Adyen's reference of the event.</param>
/// <param name="OriginalReference">
/// The reference of the payment this event modifies; empty for an authorisation.
/// </param>
/// <param name="MerchantAccountCode">The merchant account the event belongs to.</param>
/// <param name="MerchantReference">The merchant reference of the payment, the order number of the host.</param>
/// <param name="AmountValue">The amount in minor units as the integer text Adyen wrote.</param>
/// <param name="AmountCurrency">The alphabetic currency code of the amount.</param>
/// <param name="EventCode">The event code word, for example <c>AUTHORISATION</c>.</param>
/// <param name="Success">Whether the event succeeded, or <see langword="null"/> when missing.</param>
/// <param name="Signature">
/// The base64 HMAC signature Adyen computed over the item, or <see langword="null"/> when missing.
/// </param>
internal sealed record AdyenNotification(
    bool? Live,
    string? PspReference,
    string? OriginalReference,
    string? MerchantAccountCode,
    string? MerchantReference,
    string? AmountValue,
    string? AmountCurrency,
    string? EventCode,
    bool? Success,
    string? Signature)
{
    /// <summary>
    /// Tells whether this item reports a payment that was authorised, which is the event that names the payment
    /// reference a refund needs.
    /// </summary>
    /// <returns><see langword="true"/> for a successful authorisation.</returns>
    public bool IsSuccessfulAuthorisation()
    {
        return AdyenWire.ReadEventCode(EventCode) == AdyenEventCode.Authorisation && Success == true;
    }
}
