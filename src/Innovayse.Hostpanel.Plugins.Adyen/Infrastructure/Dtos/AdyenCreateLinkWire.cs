using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// The body that creates a payment link. Every name is pinned by an attribute, so the wire names never follow a C#
/// name.
/// </summary>
/// <param name="Amount">The amount to pay, in minor units.</param>
/// <param name="MerchantAccount">The merchant account the payment is made for.</param>
/// <param name="Reference">The merchant reference of the link.</param>
/// <param name="ReturnUrl">The address the payer is offered a button back to.</param>
/// <param name="Description">The text shown on the payment page.</param>
/// <param name="ShopperLocale">The language of the payment page; left out when Adyen has none for the payer.</param>
internal sealed record AdyenCreateLinkWire(
    [property: JsonPropertyName("amount")] AdyenAmountWire Amount,
    [property: JsonPropertyName("merchantAccount")] string MerchantAccount,
    [property: JsonPropertyName("reference")] string Reference,
    [property: JsonPropertyName("returnUrl")] string ReturnUrl,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("shopperLocale")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ShopperLocale);
