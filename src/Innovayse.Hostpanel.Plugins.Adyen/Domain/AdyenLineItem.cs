namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>One invoice line as Adyen takes it: a whole number of units at one unit price.</summary>
/// <param name="Description">What the line is for, cut to what Adyen takes.</param>
/// <param name="Quantity">The number of units, a whole number.</param>
/// <param name="UnitAmountMinor">The price of one unit in minor units.</param>
internal sealed record AdyenLineItem(string Description, int Quantity, long UnitAmountMinor);
