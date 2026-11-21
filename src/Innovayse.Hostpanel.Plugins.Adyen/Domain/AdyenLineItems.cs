using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// Turns the invoice lines of the host into the lines of a payment link. Adyen takes a whole number of units, and a
/// line list that does not add up to the amount charged would show the payer a different invoice from the one paid,
/// so the lines are sent only when every one is usable and together they equal the amount.
/// </summary>
internal static class AdyenLineItems
{
    /// <summary>The longest description Adyen takes for one invoice line.</summary>
    private const int MaxDescriptionLength = 10000;

    /// <summary>Builds the lines of a payment.</summary>
    /// <param name="lines">The lines the host sent, or <see langword="null"/>.</param>
    /// <param name="amountMinor">The amount charged, in minor units.</param>
    /// <returns>
    /// The lines, or <see langword="null"/> when there are none or they cannot be sent as they are: a blank
    /// description, a price or quantity that is not positive, a quantity that is not a whole number or does not fit an
    /// integer, or a total that differs from the amount.
    /// </returns>
    public static IReadOnlyList<AdyenLineItem>? From(IReadOnlyList<PaymentInvoiceLine>? lines, long amountMinor)
    {
        if (lines is not { Count: > 0 }
            || lines.Any(line => string.IsNullOrWhiteSpace(line.Description)
                || line.UnitAmountMinor <= 0
                || line.Quantity < 1
                || line.Quantity > int.MaxValue
                || line.Quantity != decimal.Truncate(line.Quantity))
            || lines.Sum(line => line.Quantity * line.UnitAmountMinor) != amountMinor)
        {
            return null;
        }

        return lines
            .Select(line => new AdyenLineItem(
                AdyenText.Truncate(line.Description.Trim(), MaxDescriptionLength),
                (int)line.Quantity,
                line.UnitAmountMinor))
            .ToArray();
    }
}
