using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// A payment link as the Checkout API returns it (create, show and update).
/// </summary>
/// <param name="Id">The payment link id; the gateway order id of this plugin.</param>
/// <param name="Status">The link status word, for example <c>active</c>.</param>
/// <param name="Url">The hosted payment page the payer is sent to.</param>
/// <param name="Reference">The merchant reference the link was created with.</param>
/// <param name="Amount">The amount of the link.</param>
internal sealed record AdyenPaymentLinkWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("url")] string? Url = null,
    [property: JsonPropertyName("reference")] string? Reference = null,
    [property: JsonPropertyName("amount")] AdyenAmountWire? Amount = null)
{
    /// <summary>
    /// Converts the wire link into the plugin's own payment link.
    /// </summary>
    /// <returns>The payment link.</returns>
    public AdyenPaymentLink ToDomain()
    {
        return new AdyenPaymentLink(Id, Status, Url, Reference, Amount?.Currency, Amount?.ToMinor());
    }
}
