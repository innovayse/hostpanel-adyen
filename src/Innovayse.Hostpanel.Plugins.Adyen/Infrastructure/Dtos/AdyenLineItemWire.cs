using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// One invoice line in a payment link body, shown on the invoice Adyen sends the payer. The host's lines carry no tax,
/// so only the price of one unit, as the amount including tax, is sent.
/// </summary>
/// <param name="Description">What the line is for.</param>
/// <param name="Quantity">The number of units, a whole number.</param>
/// <param name="AmountIncludingTax">The price of one unit in minor units.</param>
internal sealed record AdyenLineItemWire(
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("amountIncludingTax")] long AmountIncludingTax);
