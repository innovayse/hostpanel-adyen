using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The mapping from the host's page language to the shopper locale.
/// </summary>
public sealed class AdyenLocalesTests
{
    /// <summary>
    /// A language the page offers resolves in any case.
    /// </summary>
    /// <param name="language">The language.</param>
    /// <param name="locale">The expected locale.</param>
    [Theory]
    [InlineData("en", "en-US")]
    [InlineData("NL", "nl-NL")]
    [InlineData("nb", "no-NO")]
    [InlineData("no", "no-NO")]
    public void Resolve_AnOfferedLanguage_GivesItsLocale(string language, string locale)
    {
        Assert.Equal(locale, AdyenLocales.Resolve(language));
    }

    /// <summary>
    /// A language with no locale, or none, resolves to nothing, so Adyen picks its own.
    /// </summary>
    /// <param name="language">The language.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hy")]
    [InlineData("xx")]
    public void Resolve_ALanguageWithoutALocale_GivesNothing(string? language)
    {
        Assert.Null(AdyenLocales.Resolve(language));
    }
}
