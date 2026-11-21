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
/// <param name="ShopperEmail">The payer's e-mail address, which decides which methods Adyen offers and where it sends a receipt; left out when the host sent none.</param>
/// <param name="ExpiresAt">When the link stops working, as an ISO 8601 moment; left out to keep Adyen's default of 24 hours.</param>
/// <param name="AllowedPaymentMethods">The payment method types to offer and no others; left out for every method of the account.</param>
/// <param name="BlockedPaymentMethods">The payment method types never to offer; left out for none.</param>
/// <param name="ShopperName">The payer's name, which some payment methods require; left out when the host sent none that splits into two names.</param>
/// <param name="CountryCode">The payer's two-letter country, which decides the methods Adyen offers; left out when the host sent none.</param>
/// <param name="LineItems">The invoice lines; left out unless every line is whole and together they add up to the amount.</param>
internal sealed record AdyenCreateLinkWire(
    [property: JsonPropertyName("amount")] AdyenAmountWire Amount,
    [property: JsonPropertyName("merchantAccount")] string MerchantAccount,
    [property: JsonPropertyName("reference")] string Reference,
    [property: JsonPropertyName("returnUrl")] string ReturnUrl,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("shopperLocale")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ShopperLocale,
    [property: JsonPropertyName("shopperEmail")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ShopperEmail,
    [property: JsonPropertyName("expiresAt")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ExpiresAt,
    [property: JsonPropertyName("allowedPaymentMethods")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? AllowedPaymentMethods,
    [property: JsonPropertyName("blockedPaymentMethods")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? BlockedPaymentMethods,
    [property: JsonPropertyName("shopperName")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    AdyenShopperNameWire? ShopperName,
    [property: JsonPropertyName("countryCode")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? CountryCode,
    [property: JsonPropertyName("lineItems")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<AdyenLineItemWire>? LineItems);
