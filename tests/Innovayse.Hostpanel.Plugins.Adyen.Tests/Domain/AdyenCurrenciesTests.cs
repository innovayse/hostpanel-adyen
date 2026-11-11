using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The currencies the plugin charges in.
/// </summary>
public sealed class AdyenCurrenciesTests
{
    /// <summary>
    /// A currency is found by its code in any case, with its numeric code.
    /// </summary>
    /// <param name="alpha">The code.</param>
    /// <param name="numeric">The expected numeric code.</param>
    [Theory]
    [InlineData("EUR", "978")]
    [InlineData("usd", "840")]
    [InlineData("Jpy", "392")]
    [InlineData("GBP", "826")]
    public void FromAlpha_ACodeInAnyCase_FindsTheCurrencyWithItsNumericCode(string alpha, string numeric)
    {
        Assert.Equal(numeric, AdyenCurrencies.FromAlpha(alpha)?.Numeric);
    }

    /// <summary>
    /// A code the plugin does not charge in, or none, is not found.
    /// </summary>
    /// <param name="alpha">The code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("XXX")]
    [InlineData("IDR")]
    [InlineData("KWD")]
    public void FromAlpha_ACodeTheListDoesNotHold_FindsNothing(string? alpha)
    {
        Assert.Null(AdyenCurrencies.FromAlpha(alpha));
    }
}
