namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// The status of a refund request as the Checkout API answers it. Read with <see cref="AdyenWire.ReadRefundStatus"/>.
/// Values start at 1.
/// </summary>
internal enum AdyenRefundStatus
{
    /// <summary>
    /// A status this plugin does not know; treated as a refund that was not accepted.
    /// </summary>
    Unknown = 1,

    /// <summary>
    /// Adyen received the request and will process it; the outcome comes later in a refund notification.
    /// </summary>
    Received = 2,
}
