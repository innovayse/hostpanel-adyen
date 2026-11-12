using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The check of the live URL prefix, which becomes part of a host name.
/// </summary>
public sealed class AdyenUrlPrefixesTests
{
    /// <summary>
    /// A prefix of letters, digits and inner hyphens is valid.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    [Theory]
    [InlineData("1797a841fbb37ca7-Acme")]
    [InlineData("a")]
    [InlineData("AB12")]
    public void IsValid_LettersDigitsAndInnerHyphens_IsTrue(string prefix)
    {
        Assert.True(AdyenUrlPrefixes.IsValid(prefix));
    }

    /// <summary>
    /// Anything that could change which host the key is sent to is refused: dots, slashes, at signs, ports, spaces,
    /// hyphens at the ends, and a prefix too long for a host label.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("evil.example")]
    [InlineData("a/b")]
    [InlineData("a@b")]
    [InlineData("a:443")]
    [InlineData("a b")]
    [InlineData("-a")]
    [InlineData("a-")]
    [InlineData("aé")]
    public void IsValid_AnythingThatCouldChangeTheHost_IsFalse(string? prefix)
    {
        Assert.False(AdyenUrlPrefixes.IsValid(prefix));
    }

    /// <summary>
    /// A prefix of 40 characters is the longest accepted.
    /// </summary>
    [Fact]
    public void IsValid_FortyAndFortyOneCharacters_AcceptsOnlyTheFirst()
    {
        Assert.True(AdyenUrlPrefixes.IsValid(new string('a', 40)));
        Assert.False(AdyenUrlPrefixes.IsValid(new string('a', 41)));
    }
}
