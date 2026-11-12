using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The shape check of an API key.
/// </summary>
public sealed class AdyenApiKeysTests
{
    /// <summary>
    /// A key of printable characters can be sent.
    /// </summary>
    /// <param name="key">The key.</param>
    [Theory]
    [InlineData("AQEhhmfuXNWTK0Qc+iSFh2g.oAbCdEf-12_3~4=")]
    [InlineData("x")]
    public void IsWellFormed_PrintableCharacters_IsTrue(string key)
    {
        Assert.True(AdyenApiKeys.IsWellFormed(key));
    }

    /// <summary>
    /// An empty key, or one with a space, a line break, a control character or a non ASCII character, is refused.
    /// </summary>
    /// <param name="key">The key.</param>
    [Theory]
    [InlineData("")]
    [InlineData("AQE key")]
    [InlineData("AQE\r\nX-Other: 1")]
    [InlineData("AQE\tkey")]
    [InlineData("AQEékey")]
    [InlineData("AQE\u007fkey")]
    public void IsWellFormed_AKeyThatCannotBeSent_IsFalse(string key)
    {
        Assert.False(AdyenApiKeys.IsWellFormed(key));
    }
}
