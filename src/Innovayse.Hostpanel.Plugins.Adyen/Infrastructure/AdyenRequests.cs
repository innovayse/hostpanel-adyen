using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// Builds the JSON bodies this plugin sends to Adyen.
/// </summary>
internal static class AdyenRequests
{
    /// <summary>
    /// The longest description Adyen shows on the payment page.
    /// </summary>
    private const int MaxDescriptionLength = 280;

    /// <summary>
    /// Builds the create-link body: one payment link on Adyen's own payment page, with the payer offered a button back
    /// to the host's URL (the host reads the outcome from the status, not from the URL). No payment method is named, so
    /// the payer chooses on Adyen's page. The link is not reusable, which is Adyen's default, so it takes one payment.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="reference">The merchant reference of the link.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="merchantAccount">The merchant account the payment is made for.</param>
    /// <returns>The JSON body.</returns>
    public static string CreatePaymentLink(
        PaymentInstruction instruction, string reference, AdyenCurrency currency, string merchantAccount)
    {
        var body = new JsonObject
        {
            ["amount"] = Money(currency, instruction.AmountMinor),
            ["merchantAccount"] = merchantAccount,
            ["reference"] = reference,
            ["returnUrl"] = instruction.ReturnUrl,
            ["description"] = Description(instruction),
        };
        if (AdyenLocales.Resolve(instruction.Language) is { } locale)
        {
            body["shopperLocale"] = locale;
        }

        return body.ToJsonString();
    }

    /// <summary>
    /// Builds the body that expires a payment link.
    /// </summary>
    /// <returns>The JSON body.</returns>
    public static string ExpirePaymentLink()
    {
        return new JsonObject { ["status"] = AdyenWire.ExpiredWord }.ToJsonString();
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
    /// <returns>The JSON body.</returns>
    public static string Refund(AdyenCurrency currency, long amountMinor, string merchantAccount, string? hostRefundId)
    {
        var body = new JsonObject
        {
            ["amount"] = Money(currency, amountMinor),
            ["merchantAccount"] = merchantAccount,
        };
        if (hostRefundId is not null)
        {
            body["reference"] = hostRefundId;
        }

        return body.ToJsonString();
    }

    /// <summary>
    /// Builds an Adyen amount object: the currency and the amount as a whole number of minor units.
    /// </summary>
    /// <param name="currency">The currency.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The JSON object.</returns>
    private static JsonObject Money(AdyenCurrency currency, long amountMinor)
    {
        return new JsonObject
        {
            ["currency"] = currency.Alpha,
            ["value"] = amountMinor,
        };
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
