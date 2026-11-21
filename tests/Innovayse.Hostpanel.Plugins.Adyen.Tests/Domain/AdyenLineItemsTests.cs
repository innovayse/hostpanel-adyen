using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The invoice lines sent with a payment link: only when they are whole, usable and add up to the amount charged.
/// </summary>
public sealed class AdyenLineItemsTests
{
    /// <summary>
    /// Lines that add up to the amount are sent with the unit price as the amount including tax.
    /// </summary>
    [Fact]
    public void From_LinesThatAddUp_AreSentPerUnit()
    {
        var lines = new[] { new PaymentInvoiceLine("Hosting", 2m, 400), new PaymentInvoiceLine("Domain", 1m, 250) };

        var items = AdyenLineItems.From(lines, 1050);

        Assert.NotNull(items);
        Assert.Equal(2, items.Count);
        Assert.Equal("Hosting", items[0].Description);
        Assert.Equal(2, items[0].Quantity);
        Assert.Equal(400, items[0].UnitAmountMinor);
        Assert.Equal(1, items[1].Quantity);
    }

    /// <summary>
    /// No lines, or lines that are not whole, not positive, unnamed or do not add up to the amount, are left out
    /// together, so the payer never sees an invoice that differs from what was charged.
    /// </summary>
    /// <param name="description">The line description.</param>
    /// <param name="quantity">The quantity.</param>
    /// <param name="unitAmount">The unit price in minor units.</param>
    /// <param name="amount">The amount charged.</param>
    [Theory]
    [InlineData("Hosting", 1.5, 200, 300)]
    [InlineData("Hosting", 0.5, 200, 100)]
    [InlineData("Hosting", 0, 200, 0)]
    [InlineData("Hosting", 1, 0, 0)]
    [InlineData("Hosting", 1, -200, -200)]
    [InlineData(" ", 1, 200, 200)]
    [InlineData("Hosting", 1, 200, 201)]
    [InlineData("Hosting", 3000000000, 1, 3000000000)]
    public void From_UnusableLines_AreLeftOut(string description, double quantity, long unitAmount, long amount)
    {
        var lines = new[] { new PaymentInvoiceLine(description, (decimal)quantity, unitAmount) };

        Assert.Null(AdyenLineItems.From(lines, amount));
    }

    /// <summary>
    /// A missing or empty list gives nothing.
    /// </summary>
    /// <param name="useEmptyList">Whether to pass an empty list instead of none.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void From_NoLines_GiveNothing(bool useEmptyList)
    {
        Assert.Null(AdyenLineItems.From(useEmptyList ? [] : null, 100));
    }
}
