using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The words Adyen writes and reads on the wire, spelled out one by one. Nothing is derived from an enum name, so an
/// edit of an enum can never change a word sent to Adyen, and a word that is not exactly one of the documented ones
/// reads as unknown, whatever its case, however it is separated and whether or not it is a number.
/// </summary>
internal static class AdyenWire
{
    /// <summary>
    /// The link status word for a link that can no longer be paid; also the word that expires one.
    /// </summary>
    public const string ExpiredWord = "expired";

    /// <summary>
    /// The link status word for a link that can still be paid.
    /// </summary>
    private const string ActiveWord = "active";

    /// <summary>
    /// The link status word for a payer who is paying with a method that confirms later.
    /// </summary>
    private const string PaymentPendingWord = "paymentPending";

    /// <summary>
    /// The link status word for a payment the payer completed.
    /// </summary>
    private const string CompletedWord = "completed";

    /// <summary>
    /// The link status word the status list of the API names beside the completed one.
    /// </summary>
    private const string PaidWord = "paid";

    /// <summary>
    /// The event code of an authorisation notification.
    /// </summary>
    private const string AuthorisationWord = "AUTHORISATION";

    /// <summary>
    /// The status word of a refund request Adyen accepted.
    /// </summary>
    private const string ReceivedWord = "received";

    /// <summary>
    /// Reads the status word of a payment link.
    /// </summary>
    /// <param name="raw">The word as Adyen sent it; may be <see langword="null"/>.</param>
    /// <returns>The status, or unknown for a word that is not exactly a documented one.</returns>
    public static AdyenLinkStatus ReadLinkStatus(string? raw)
    {
        return raw switch
        {
            ActiveWord => AdyenLinkStatus.Active,
            PaymentPendingWord => AdyenLinkStatus.PaymentPending,
            ExpiredWord => AdyenLinkStatus.Expired,
            CompletedWord => AdyenLinkStatus.Completed,
            PaidWord => AdyenLinkStatus.Paid,
            _ => AdyenLinkStatus.Unknown,
        };
    }

    /// <summary>
    /// Reads the event code of a notification item.
    /// </summary>
    /// <param name="raw">The code as Adyen sent it; may be <see langword="null"/>.</param>
    /// <returns>The event, or unknown for a code the plugin does not act on.</returns>
    public static AdyenEventCode ReadEventCode(string? raw)
    {
        return raw switch
        {
            AuthorisationWord => AdyenEventCode.Authorisation,
            _ => AdyenEventCode.Unknown,
        };
    }

    /// <summary>
    /// Reads the status word of a refund request.
    /// </summary>
    /// <param name="raw">The word as Adyen sent it; may be <see langword="null"/>.</param>
    /// <returns>The status, or unknown for a word that is not exactly the documented one.</returns>
    public static AdyenRefundStatus ReadRefundStatus(string? raw)
    {
        return raw switch
        {
            ReceivedWord => AdyenRefundStatus.Received,
            _ => AdyenRefundStatus.Unknown,
        };
    }
}
