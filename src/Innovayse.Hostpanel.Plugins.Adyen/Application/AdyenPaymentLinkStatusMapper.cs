using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application;

/// <summary>
/// Turns an Adyen payment link into the status the host understands. Every status handed to the host is built here.
/// </summary>
internal static class AdyenPaymentLinkStatusMapper
{
    /// <summary>
    /// Maps a payment link. An answer that is not for the link that was asked about is never believed, whatever it
    /// says: it is pending, which credits and declines nothing. A link is paid only when Adyen says it is completed and
    /// the answer checks out: its currency is one this plugin knows, and its amount is a whole positive number of minor
    /// units. Otherwise it is pending, so a half readable answer never pays an invoice. An expired link is declined, and
    /// everything Adyen has not finished (active, payment pending) or a status this plugin does not know is pending.
    /// </summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <param name="paymentReference">
    /// The payment reference the webhook recorded for the link, or <see langword="null"/> when none is recorded.
    /// </param>
    /// <param name="logger">Logger for the warning written when an answer does not check out.</param>
    /// <returns>
    /// The mapped status, with the payment reference as transaction id (the link id while none is recorded) and the
    /// amount when paid, and the documented word of the link status (<c>unknown</c> for one the plugin does not know) as the gateway status text.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The status read from the link is not a defined status.</exception>
    public static GatewayPaymentStatus Map(
        AdyenPaymentLink link, string requestedId, string? paymentReference, ILogger logger)
    {
        var status = AdyenWire.ReadLinkStatus(link.Status);

        // The host is given the documented word of the status, never the text Adyen sent: an unknown status is reported
        // as unknown whatever it said.
        var word = AdyenWire.WordOf(status);
        if (status is AdyenLinkStatus.Completed or AdyenLinkStatus.Paid or AdyenLinkStatus.Expired
            && !link.IsFor(requestedId))
        {
            return Unusable(requestedId, word, logger);
        }

        switch (status)
        {
            case AdyenLinkStatus.Completed:
            case AdyenLinkStatus.Paid:
                return MapPaid(link, requestedId, word, paymentReference, logger);
            case AdyenLinkStatus.Expired:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, word);
            case AdyenLinkStatus.Active:
            case AdyenLinkStatus.PaymentPending:
            case AdyenLinkStatus.Unknown:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, word);
            default:
                throw new ArgumentOutOfRangeException(nameof(link), status, "Unknown Adyen link status.");
        }
    }

    /// <summary>
    /// Tells whether Adyen calls a payment link completed, which is what a refund needs.
    /// </summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <returns><see langword="true"/> for a completed or paid link.</returns>
    public static bool IsPaid(AdyenPaymentLink link)
    {
        return AdyenWire.ReadLinkStatus(link.Status) is AdyenLinkStatus.Completed or AdyenLinkStatus.Paid;
    }

    /// <summary>
    /// Maps a link Adyen calls completed, failing closed when the answer does not check out.
    /// </summary>
    /// <param name="link">The payment link as Adyen reports it, already known to be the one asked about.</param>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <param name="word">The documented word of the link status, which the host is given.</param>
    /// <param name="paymentReference">The payment reference the webhook recorded, or <see langword="null"/>.</param>
    /// <param name="logger">Logger for the warning.</param>
    /// <returns>
    /// Paid when the currency and amount are good, otherwise pending with a warning. The transaction id is the payment
    /// reference when one is recorded and the link id otherwise.
    /// </returns>
    private static GatewayPaymentStatus MapPaid(
        AdyenPaymentLink link, string requestedId, string word, string? paymentReference, ILogger logger)
    {
        var currency = AdyenCurrencies.FromAlpha(link.CurrencyCode);
        if (currency is null || link.AmountMinor is null)
        {
            return Unusable(requestedId, word, logger);
        }

        // The webhook is what reports the payment reference. A payment settles without it, so an install with no webhook
        // keeps working: its transaction id is the link id, and a refund then reads the reference from the store.
        var transactionId = string.IsNullOrWhiteSpace(paymentReference) ? link.Id : paymentReference;
        return new GatewayPaymentStatus(
            GatewayPaymentState.Paid, transactionId, word, link.AmountMinor, currency.Numeric);
    }

    /// <summary>
    /// Keeps an answer that does not check out pending, and writes the warning.
    /// </summary>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <param name="word">The documented word of the link status, which the host is given.</param>
    /// <param name="logger">Logger for the warning.</param>
    /// <returns>A pending status that carries no transaction id and no amount.</returns>
    private static GatewayPaymentStatus Unusable(string requestedId, string word, ILogger logger)
    {
        logger.LogWarning(
            "Adyen payment link {LinkId} reports a final state but its id, currency or amount does not check out, so "
            + "it is reported as pending",
            requestedId);
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, word);
    }
}
