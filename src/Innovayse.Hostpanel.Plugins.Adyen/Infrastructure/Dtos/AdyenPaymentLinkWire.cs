using System.Globalization;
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
/// <param name="UpdatedAt">When the status of the link last changed, as ISO 8601 text.</param>
internal sealed record AdyenPaymentLinkWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("url")] string? Url = null,
    [property: JsonPropertyName("reference")] string? Reference = null,
    [property: JsonPropertyName("amount")] AdyenAmountWire? Amount = null,
    [property: JsonPropertyName("updatedAt")] string? UpdatedAt = null)
{
    /// <summary>
    /// Converts the wire link into the plugin's own payment link.
    /// </summary>
    /// <returns>The payment link.</returns>
    public AdyenPaymentLink ToDomain()
    {
        return new AdyenPaymentLink(
            Id, Status, Url, Reference, Amount?.Currency, Amount?.ToMinor(), ReadUpdatedAt());
    }

    /// <summary>
    /// Reads the time of the last status change.
    /// </summary>
    /// <returns>The time, or <see langword="null"/> when it is missing or does not read as a date.</returns>
    private DateTimeOffset? ReadUpdatedAt()
    {
        if (DateTimeOffset.TryParse(UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        return null;
    }
}
