using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The reading of the payer's country code.
/// </summary>
public sealed class AdyenCountriesTests
{
    /// <summary>
    /// Two ASCII letters are a code, in upper case, with the spaces around them dropped.
    /// </summary>
    /// <param name="country">The code the host sent.</param>
    /// <param name="expected">The normalized code.</param>
    [Theory]
    [InlineData("AM", "AM")]
    [InlineData("nl", "NL")]
    [InlineData(" de ", "DE")]
    public void Normalize_TwoLetters_GiveTheUpperCaseCode(string country, string expected)
    {
        Assert.Equal(expected, AdyenCountries.Normalize(country));
    }

    /// <summary>
    /// Anything else gives nothing, so a malformed value is never sent.
    /// </summary>
    /// <param name="country">The code the host sent.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("ARM")]
    [InlineData("A1")]
    [InlineData("ÄÖ")]
    public void Normalize_AnythingElse_GivesNothing(string? country)
    {
        Assert.Null(AdyenCountries.Normalize(country));
    }
}
