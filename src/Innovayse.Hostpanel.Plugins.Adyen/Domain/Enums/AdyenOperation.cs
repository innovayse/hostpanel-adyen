namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// The calls this plugin makes to Adyen, named in log lines and error messages. Values start at 1.
/// </summary>
internal enum AdyenOperation
{
    /// <summary>
    /// Creates a payment link.
    /// </summary>
    CreatePaymentLink = 1,

    /// <summary>
    /// Reads a payment link.
    /// </summary>
    GetPaymentLink = 2,

    /// <summary>
    /// Expires a payment link so it can no longer be paid.
    /// </summary>
    ExpirePaymentLink = 3,

    /// <summary>
    /// Refunds a captured payment.
    /// </summary>
    CreateRefund = 4,

    /// <summary>
    /// Reading the API credential behind the key, which proves the key works.
    /// </summary>
    VerifyApiKey = 5,
}
