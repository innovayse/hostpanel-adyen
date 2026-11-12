using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// A refund request as the Checkout API answers it.
/// </summary>
/// <param name="PspReference">
/// Adyen's reference of the refund request; the reference this plugin hands back to the host.
/// </param>
/// <param name="PaymentPspReference">The payment reference the refund was made against.</param>
/// <param name="Status">The status word, for example <c>received</c>.</param>
internal sealed record AdyenRefundWire(
    [property: JsonPropertyName("pspReference")] string? PspReference,
    [property: JsonPropertyName("paymentPspReference")] string? PaymentPspReference,
    [property: JsonPropertyName("status")] string? Status)
{
    /// <summary>
    /// Converts the wire refund into the plugin's own refund.
    /// </summary>
    /// <returns>The refund.</returns>
    public AdyenRefund ToDomain()
    {
        return new AdyenRefund(PspReference, PaymentPspReference, Status);
    }
}
