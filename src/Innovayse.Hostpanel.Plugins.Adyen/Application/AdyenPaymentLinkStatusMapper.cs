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
    /// units. Otherwise it is pending, so a half readable answer never pays an invoice. An expired link is declined,
    /// and everything Adyen has not finished (active, payment pending) or a status this plugin does not know is
    /// pending.
    /// </summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <param name="logger">Logger for the warning written when an answer does not check out.</param>
    /// <returns>The mapped status, with the link id as transaction id and the amount when paid.</returns>
    public static GatewayPaymentStatus Map(AdyenPaymentLink link, string requestedId, ILogger logger)
    {
        var status = AdyenWire.ReadLinkStatus(link.Status);
        if (status is AdyenLinkStatus.Completed or AdyenLinkStatus.Paid or AdyenLinkStatus.Expired
            && !link.IsFor(requestedId))
        {
            return Unusable(link, requestedId, logger);
        }

        switch (status)
        {
            case AdyenLinkStatus.Completed:
            case AdyenLinkStatus.Paid:
                return MapPaid(link, requestedId, logger);
            case AdyenLinkStatus.Expired:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, link.Status);
            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, link.Status);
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
    /// <param name="logger">Logger for the warning.</param>
    /// <returns>Paid when the currency and amount are good, otherwise pending.</returns>
    private static GatewayPaymentStatus MapPaid(AdyenPaymentLink link, string requestedId, ILogger logger)
    {
        var currency = AdyenCurrencies.FromAlpha(link.CurrencyCode);
        if (currency is null || link.AmountMinor is null)
        {
            return Unusable(link, requestedId, logger);
        }

        return new GatewayPaymentStatus(
            GatewayPaymentState.Paid, link.Id, link.Status, link.AmountMinor, currency.Numeric);
    }

    /// <summary>
    /// Keeps an answer that does not check out pending, and writes the warning.
    /// </summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <param name="logger">Logger for the warning.</param>
    /// <returns>A pending status that carries no transaction id and no amount.</returns>
    private static GatewayPaymentStatus Unusable(AdyenPaymentLink link, string requestedId, ILogger logger)
    {
        logger.LogWarning(
            "Adyen payment link {LinkId} reports a final state but its id, currency or amount does not check out, "
            + "so it is reported as pending",
            requestedId);
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, link.Status);
    }
}
