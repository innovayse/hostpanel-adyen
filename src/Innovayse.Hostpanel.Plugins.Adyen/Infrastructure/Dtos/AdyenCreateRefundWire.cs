using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// The body that refunds a payment. Every name is pinned by an attribute, so the wire names never follow a C# name.
/// </summary>
/// <param name="Amount">The amount to refund, in minor units.</param>
/// <param name="MerchantAccount">The merchant account the payment was made for.</param>
/// <param name="Reference">The host's refund id kept at Adyen; left out when there is none.</param>
internal sealed record AdyenCreateRefundWire(
    [property: JsonPropertyName("amount")] AdyenAmountWire Amount,
    [property: JsonPropertyName("merchantAccount")] string MerchantAccount,
    [property: JsonPropertyName("reference")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Reference);
