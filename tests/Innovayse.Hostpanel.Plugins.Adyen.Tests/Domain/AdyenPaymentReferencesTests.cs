using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The merchant reference format of the plugin and the store keys made from it.
/// </summary>
public sealed class AdyenPaymentReferencesTests
{
    /// <summary>
    /// The longest order number and the prefix together fill exactly the reference Adyen accepts.
    /// </summary>
    [Fact]
    public void MaxOrderNumberLength_WithThePrefix_FillsTheMaximumReference()
    {
        Assert.Equal(
            AdyenPaymentReferences.MaxReferenceLength,
            AdyenPaymentReferences.Prefix.Length + AdyenPaymentReferences.MaxOrderNumberLength);
    }

    /// <summary>
    /// An order number becomes the prefix followed by the order number.
    /// </summary>
    [Fact]
    public void ForOrder_AnOrderNumber_IsPrefixedWithTheFormatOfThePlugin()
    {
        Assert.Equal("hostpanel-INV-1", AdyenPaymentReferences.ForOrder("INV-1"));
    }

    /// <summary>
    /// The longest order number still gives a reference Adyen accepts.
    /// </summary>
    [Fact]
    public void ForOrder_TheLongestOrderNumber_FitsTheReferenceLimit()
    {
        var reference = AdyenPaymentReferences.ForOrder(new string('1', AdyenPaymentReferences.MaxOrderNumberLength));

        Assert.Equal(AdyenPaymentReferences.MaxReferenceLength, reference.Length);
    }

    /// <summary>
    /// A blank order number is refused.
    /// </summary>
    [Fact]
    public void ForOrder_ABlankOrderNumber_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => AdyenPaymentReferences.ForOrder(string.Empty));
        Assert.Throws<ArgumentException>(() => AdyenPaymentReferences.ForOrder("   "));
    }

    /// <summary>
    /// An order number a character too long is refused.
    /// </summary>
    [Fact]
    public void ForOrder_AnOrderNumberOneCharacterTooLong_IsRefused()
    {
        var tooLong = new string('1', AdyenPaymentReferences.MaxOrderNumberLength + 1);

        Assert.Throws<ArgumentException>(() => AdyenPaymentReferences.ForOrder(tooLong));
    }

    /// <summary>
    /// A reference the plugin made is its own.
    /// </summary>
    [Fact]
    public void IsOwn_AReferenceOfThePlugin_IsTrue()
    {
        Assert.True(AdyenPaymentReferences.IsOwn(AdyenPaymentReferences.ForOrder("INV-1")));
    }

    /// <summary>
    /// A reference of anything else is not its own: another format, the bare prefix, a wrong case or none.
    /// </summary>
    /// <param name="reference">The merchant reference.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("INV-1")]
    [InlineData("hostpanel-")]
    [InlineData("Hostpanel-INV-1")]
    [InlineData(" hostpanel-INV-1")]
    [InlineData("xhostpanel-INV-1")]
    public void IsOwn_AnyOtherReference_IsFalse(string? reference)
    {
        Assert.False(AdyenPaymentReferences.IsOwn(reference));
    }

    /// <summary>
    /// A reference longer than Adyen takes is not its own.
    /// </summary>
    [Fact]
    public void IsOwn_ATooLongReference_IsFalse()
    {
        Assert.False(AdyenPaymentReferences.IsOwn(AdyenPaymentReferences.Prefix + new string('1', 71)));
    }

    /// <summary>
    /// A store key is made of letters, digits and colons only, whatever the reference holds, and differs per reference.
    /// </summary>
    [Fact]
    public void KeyFor_AnyReference_IsAValidStoreKeyThatDiffersPerReference()
    {
        var key = AdyenPaymentReferences.KeyFor("hostpanel-INV/2026 #1 éè");

        Assert.Matches("^[a-z0-9:]{1,200}$", key);
        Assert.Equal(key, AdyenPaymentReferences.KeyFor("hostpanel-INV/2026 #1 éè"));
        Assert.NotEqual(key, AdyenPaymentReferences.KeyFor("hostpanel-INV/2026 #2 éè"));
    }

    /// <summary>
    /// The digest that names an entry is 32 hexadecimal characters, and the key of a digest is the key of its
    /// reference.
    /// </summary>
    [Fact]
    public void DigestOf_AReference_IsThirtyTwoHexCharactersAndNamesTheKey()
    {
        var digest = AdyenPaymentReferences.DigestOf("hostpanel-INV-1");

        Assert.Matches("^[0-9a-f]{32}$", digest);
        Assert.Equal(AdyenPaymentReferences.KeyFor("hostpanel-INV-1"), AdyenPaymentReferences.KeyOfDigest(digest));
    }

    /// <summary>
    /// A blank merchant reference has no store key.
    /// </summary>
    [Fact]
    public void KeyFor_ABlankReference_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => AdyenPaymentReferences.KeyFor(" "));
    }

    /// <summary>
    /// Only a digest of exactly the right length in lower case hexadecimal is read as one, so a damaged line of the
    /// index never names a key.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether it is a digest.</param>
    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF", false)]
    [InlineData("0123456789abcdef0123456789abcde", false)]
    [InlineData("0123456789abcdef0123456789abcdef0", false)]
    [InlineData("0123456789abcdef0123456789abcdeg", false)]
    [InlineData("", false)]
    public void IsDigest_AText_IsADigestOnlyWhenItIsExactlyOne(string text, bool expected)
    {
        Assert.Equal(expected, AdyenPaymentReferences.IsDigest(text));
        Assert.True(AdyenPaymentReferences.IsDigest(AdyenPaymentReferences.DigestOf("hostpanel-INV-1")));
    }
}
