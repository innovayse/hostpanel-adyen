using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;

/// <summary>
/// The calls this plugin makes to Adyen. The application layer depends on this port, never on the HTTP client behind
/// it.
/// </summary>
internal interface IAdyenApi
{
    /// <summary>
    /// Creates a payment link. Adyen answers with the link id and the hosted payment page to send the payer to.
    /// </summary>
    /// <param name="instruction">The payment to start.</param>
    /// <param name="reference">
    /// The merchant reference of the link, made by <c>AdyenPaymentReferences.ForOrder</c>.
    /// </param>
    /// <param name="currency">The currency to charge in.</param>
    /// <param name="options">The administrator's choices for every link: expiry and the payment methods offered.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created payment link.</returns>
    Task<AdyenPaymentLink> CreatePaymentLinkAsync(
        PaymentInstruction instruction, string reference, AdyenCurrency currency, AdyenLinkOptions options, CancellationToken ct);

    /// <summary>
    /// Reads a payment link.
    /// </summary>
    /// <param name="linkId">The payment link id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment link.</returns>
    Task<AdyenPaymentLink> GetPaymentLinkAsync(string linkId, CancellationToken ct);

    /// <summary>
    /// Expires a payment link that is not paid, so it can no longer be used to pay.
    /// </summary>
    /// <param name="linkId">The payment link id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment link as it stands after the update.</returns>
    Task<AdyenPaymentLink> ExpirePaymentLinkAsync(string linkId, CancellationToken ct);

    /// <summary>
    /// Refunds a captured payment, fully or partly.
    /// </summary>
    /// <param name="paymentReference">The payment reference Adyen reported for the payment.</param>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <param name="hostRefundId">
    /// The host's refund id, kept at Adyen as the refund's reference, or <see langword="null"/> for none.
    /// </param>
    /// <param name="idempotencyKey">
    /// The idempotency key of this refund; the same key returns the first answer instead of refunding again.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund request as Adyen answered it.</returns>
    Task<AdyenRefund> CreateRefundAsync(
        string paymentReference,
        AdyenCurrency currency,
        long amountMinor,
        string? hostRefundId,
        string idempotencyKey,
        CancellationToken ct);

    /// <summary>Reads the API credential behind the key from the Management API, which proves the key works.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when Adyen has answered.</returns>
    /// <remarks>A key Adyen refuses, a key without the Management API role and a failure to reach Adyen are raised as the plugin's API exception, which carries the HTTP status.</remarks>
    Task VerifyApiKeyAsync(CancellationToken ct);
}
