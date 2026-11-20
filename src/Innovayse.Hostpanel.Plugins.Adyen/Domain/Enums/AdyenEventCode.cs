namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// The kind of event a webhook notification reports (<c>AUTHORISATION</c> and so on). Read with
/// <see cref="AdyenWire.ReadEventCode"/>. Values start at 1.
/// </summary>
internal enum AdyenEventCode
{
    /// <summary>
    /// An event this plugin does not act on.
    /// </summary>
    Unknown = 1,

    /// <summary>
    /// A payment was authorised or refused; with a successful outcome it names the payment reference a refund needs.
    /// </summary>
    Authorisation = 2,

    /// <summary>
    /// A refund was processed; with an unsuccessful outcome the money did not go back to the payer.
    /// </summary>
    Refund = 3,

    /// <summary>
    /// A cancellation was processed.
    /// </summary>
    Cancellation = 4,

    /// <summary>
    /// The payer disputed a payment with the card issuer.
    /// </summary>
    Chargeback = 5,

    /// <summary>
    /// A chargeback is about to be raised, so the payment can still be defended or refunded.
    /// </summary>
    NotificationOfChargeback = 6,

    /// <summary>
    /// The issuer asked for information about a payment.
    /// </summary>
    RequestForInformation = 7,

    /// <summary>
    /// A stored payment method was created for a shopper.
    /// </summary>
    RecurringContract = 8,
}
