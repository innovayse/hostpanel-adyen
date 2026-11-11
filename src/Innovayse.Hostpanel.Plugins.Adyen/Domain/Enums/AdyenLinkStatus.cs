namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// The status of a payment link as the Checkout API reports it (<c>active</c>, <c>completed</c> and so on). Read with
/// <see cref="AdyenWire.ReadLinkStatus"/>. Values start at 1.
/// </summary>
internal enum AdyenLinkStatus
{
    /// <summary>
    /// A status this plugin does not know; treated as not finished.
    /// </summary>
    Unknown = 1,

    /// <summary>
    /// The link can still be used to pay.
    /// </summary>
    Active = 2,

    /// <summary>
    /// The payer is paying with a method that confirms later; no money is settled yet.
    /// </summary>
    PaymentPending = 3,

    /// <summary>
    /// The link expired, or was expired by the merchant, and can no longer be used to pay.
    /// </summary>
    Expired = 4,

    /// <summary>
    /// The payer completed the payment.
    /// </summary>
    Completed = 5,

    /// <summary>
    /// The payment was made; the status list of the API names it beside <see cref="Completed"/>.
    /// </summary>
    Paid = 6,
}
