using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The merchant reference format of the plugin and the store keys made from it.
/// </summary>
public sealed class AdyenPaymentReferencesTests
{
    /// <summary>
    /// The prefix length the limits are worked out from is the length of the prefix.
    /// </summary>
    [Fact]
    public void PrefixLength_TheConstant_IsTheLengthOfThePrefix()
    {
        Assert.Equal(AdyenPaymentReferences.Prefix.Length, AdyenPaymentReferences.PrefixLength);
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
    /// A blank order number, and one a character too long, are refused.
    /// </summary>
    /// <param name="length">The length of the order number; 0 for an empty one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(AdyenPaymentReferences.MaxOrderNumberLength + 1)]
    public void ForOrder_ABlankOrATooLongOrderNumber_IsRefused(int length)
    {
        Assert.Throws<ArgumentException>(() => AdyenPaymentReferences.ForOrder(new string('1', length)));
        Assert.Throws<ArgumentException>(() => AdyenPaymentReferences.ForOrder("   "));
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
}
