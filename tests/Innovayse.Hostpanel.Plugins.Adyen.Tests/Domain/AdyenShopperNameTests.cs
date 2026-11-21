using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The split of the payer's full name into the two names Adyen requires.
/// </summary>
public sealed class AdyenShopperNameTests
{
    /// <summary>
    /// The first word is the first name and the rest is the last name, whatever the spacing.
    /// </summary>
    /// <param name="fullName">The full name.</param>
    /// <param name="first">The expected first name.</param>
    /// <param name="last">The expected last name.</param>
    [Theory]
    [InlineData("Ada Lovelace", "Ada", "Lovelace")]
    [InlineData("  Ada   Lovelace  ", "Ada", "Lovelace")]
    [InlineData("Jan van der Berg", "Jan", "van der Berg")]
    public void From_AFullName_SplitsAtTheFirstWord(string fullName, string first, string last)
    {
        var name = AdyenShopperName.From(fullName);

        Assert.Equal(new AdyenShopperName(first, last), name);
    }

    /// <summary>
    /// A blank name or a single word gives nothing, because Adyen needs both names and the plugin invents none.
    /// </summary>
    /// <param name="fullName">The full name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Madonna")]
    public void From_ABlankOrSingleWordName_GivesNothing(string? fullName)
    {
        Assert.Null(AdyenShopperName.From(fullName));
    }

    /// <summary>
    /// A name longer than Adyen takes is cut to the limit, so it never makes Adyen refuse the link.
    /// </summary>
    [Fact]
    public void From_ALongName_IsCutToTheLimit()
    {
        var name = AdyenShopperName.From(new string('a', 200) + " " + new string('b', 200));

        Assert.NotNull(name);
        Assert.Equal(AdyenShopperName.MaxLength, name.FirstName.Length);
        Assert.Equal(AdyenShopperName.MaxLength, name.LastName.Length);
    }
}
