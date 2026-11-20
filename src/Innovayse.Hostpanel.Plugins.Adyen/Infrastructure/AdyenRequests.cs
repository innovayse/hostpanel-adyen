using System.Globalization;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// Builds the typed bodies this plugin sends to Adyen.
/// </summary>
internal static class AdyenRequests
{
    /// <summary>
    /// The longest description Adyen shows on the payment page.
    /// </summary>
    private const int MaxDescriptionLength = 280;

    /// <summary>The longest e-mail address Adyen accepts for a shopper.</summary>
    private const int MaxEmailLength = 254;

    /// <summary>The format of the expiry moment: ISO 8601 in UTC, to the second.</summary>
    private const string ExpiryFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>
    /// Builds the create-link body: one payment link on Adyen's own payment page, with the payer offered a button back
    /// to the host's URL (the host reads the outcome from the status, not from the URL). No payment method is named, so
    /// the payer chooses on Adyen's page. The link is not reusable, which is Adyen's default, so it takes one payment.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="reference">The merchant reference of the link.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="options">The saved link options: expiry and the allowed and blocked payment methods.</param>
    /// <param name="merchantAccount">The merchant account the payment is made for.</param>
    /// <returns>The body.</returns>
    public static AdyenCreateLinkWire CreatePaymentLink(
        PaymentInstruction instruction, string reference, AdyenCurrency currency, AdyenLinkOptions options, string merchantAccount)
    {
        return new AdyenCreateLinkWire(
            AdyenAmountWire.Of(currency.Alpha, instruction.AmountMinor),
            merchantAccount,
            reference,
            instruction.ReturnUrl,
            Description(instruction),
            AdyenLocales.Resolve(instruction.Language),
            ShopperEmail(instruction.PayerEmail),
            options.ExpiresAt?.ToString(ExpiryFormat, CultureInfo.InvariantCulture),
            options.AllowedPaymentMethods.Count > 0 ? options.AllowedPaymentMethods : null,
            options.BlockedPaymentMethods.Count > 0 ? options.BlockedPaymentMethods : null);
    }

    /// <summary>
    /// Builds the body that expires a payment link.
    /// </summary>
    /// <returns>The body.</returns>
    public static AdyenExpireLinkWire ExpirePaymentLink()
    {
        return new AdyenExpireLinkWire(AdyenWire.ExpiredWord);
    }

    /// <summary>
    /// Builds the refund body for a payment.
    /// </summary>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <param name="merchantAccount">The merchant account the payment was made for.</param>
    /// <param name="hostRefundId">
    /// The host's refund id, kept at Adyen as the refund's reference; <see langword="null"/> to send none.
    /// </param>
    /// <returns>The body.</returns>
    public static AdyenCreateRefundWire Refund(
        AdyenCurrency currency, long amountMinor, string merchantAccount, string? hostRefundId)
    {
        return new AdyenCreateRefundWire(
            AdyenAmountWire.Of(currency.Alpha, amountMinor), merchantAccount, hostRefundId);
    }

    /// <summary>Prepares the payer's e-mail address for Adyen.</summary>
    /// <param name="value">The address the host sent, or <see langword="null"/>.</param>
    /// <returns>The trimmed address when it has an at sign, no white space and fits Adyen's limit; otherwise <see langword="null"/>, so a malformed address never makes Adyen refuse the link.</returns>
    internal static string? ShopperEmail(string? value)
    {
        var email = value?.Trim();
        return email is { Length: > 0 and <= MaxEmailLength } && email.Contains('@') && !email.Any(char.IsWhiteSpace) ? email : null;
    }

    /// <summary>
    /// Chooses the text shown on the payment page: the invoice text, else the order number, cut to what Adyen shows.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <returns>The description.</returns>
    private static string Description(PaymentInstruction instruction)
    {
        var text = string.IsNullOrWhiteSpace(instruction.Description)
            ? instruction.OrderNumber
            : instruction.Description;
        if (text.Length <= MaxDescriptionLength)
        {
            return text;
        }

        // A cut between the two halves of a surrogate pair would leave a broken character, so the half is dropped too.
        var cut = text[..MaxDescriptionLength];
        return char.IsHighSurrogate(cut[^1]) ? cut[..^1] : cut;
    }
}
