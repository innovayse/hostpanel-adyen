using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application;

/// <summary>Turns an Adyen payment link into the status the host understands. Every status handed to the host is built here.</summary>
internal static class AdyenPaymentLinkStatusMapper
{
    /// <summary>
    /// Maps a payment link. A link is paid only when Adyen says it is completed and the answer checks out: it is the link that
    /// was asked for, its currency is one this plugin knows, and its amount is a whole positive number of minor units.
    /// Otherwise it is pending, which credits nothing, so a half readable answer never pays an invoice. An expired link is
    /// declined, and everything Adyen has not finished (active, payment pending) or a status this plugin does not know is pending.
    /// </summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <param name="logger">Logger for the warning written when a completed answer does not check out.</param>
    /// <returns>The mapped status, with the link id as transaction id and the amount when paid.</returns>
    public static GatewayPaymentStatus Map(AdyenPaymentLink link, string requestedId, ILogger logger)
    {
        switch (AdyenWire.Parse(link.Status, AdyenLinkStatus.Unknown))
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

    /// <summary>Tells whether Adyen calls a payment link completed, which is what a refund needs.</summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <returns><see langword="true"/> for a completed or paid link.</returns>
    public static bool IsPaid(AdyenPaymentLink link)
    {
        return AdyenWire.Parse(link.Status, AdyenLinkStatus.Unknown) is AdyenLinkStatus.Completed or AdyenLinkStatus.Paid;
    }

    /// <summary>Maps a link Adyen calls completed, failing closed when the answer does not check out.</summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <param name="requestedId">The link id the host asked about.</param>
    /// <param name="logger">Logger for the warning.</param>
    /// <returns>Paid when the id, currency and amount are all good, otherwise pending.</returns>
    private static GatewayPaymentStatus MapPaid(AdyenPaymentLink link, string requestedId, ILogger logger)
    {
        var currency = AdyenCurrencies.FromAlpha(link.CurrencyCode);
        if (!link.IsFor(requestedId) || currency is null || link.AmountMinor is null)
        {
            logger.LogWarning(
                "Adyen payment link {LinkId} reads completed but its id, currency or amount does not check out, so it is reported as pending",
                requestedId);
            return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, link.Status);
        }

        return new GatewayPaymentStatus(GatewayPaymentState.Paid, link.Id, link.Status, link.AmountMinor, currency.Numeric);
    }
}
