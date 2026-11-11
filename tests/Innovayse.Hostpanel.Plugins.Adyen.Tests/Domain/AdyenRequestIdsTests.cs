using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>The idempotency keys Adyen deduplicates by, and the store key of a payment reference.</summary>
public sealed class AdyenRequestIdsTests
{
    /// <summary>The longest idempotency key Adyen accepts.</summary>
    private const int MaxKeyLength = 64;

    /// <summary>The key of a create call is the same for the same body and differs when the body differs, and fits the length Adyen accepts.</summary>
    [Fact]
    public void ForPaymentLink_IsStableForOneBodyAndNewForAnother()
    {
        var first = AdyenRequestIds.ForPaymentLink("{\"amount\":1}");

        Assert.Equal(first, AdyenRequestIds.ForPaymentLink("{\"amount\":1}"));
        Assert.NotEqual(first, AdyenRequestIds.ForPaymentLink("{\"amount\":2}"));
        Assert.Equal(MaxKeyLength, first.Length);
    }

    /// <summary>The key of a refund is the same for the same host refund id and new for another, even when the ids share a long beginning.</summary>
    [Fact]
    public void ForRefund_IsStableForOneRefundIdAndNewForAnother()
    {
        var shared = new string('a', 60);
        var first = AdyenRequestIds.ForRefund(shared + "1");

        Assert.Equal(first, AdyenRequestIds.ForRefund(shared + "1"));
        Assert.NotEqual(first, AdyenRequestIds.ForRefund(shared + "2"));
        Assert.Equal(MaxKeyLength, first.Length);
    }

    /// <summary>A refund without an id gets a new key every time, since two refunds of one amount are both legitimate.</summary>
    [Fact]
    public void ForRefund_WithoutAnId_IsNewEveryTime()
    {
        Assert.NotEqual(AdyenRequestIds.ForRefund(), AdyenRequestIds.ForRefund());
        Assert.Equal(MaxKeyLength, AdyenRequestIds.ForRefund().Length);
    }

    /// <summary>A link key and a refund key never coincide, whatever text they are built from.</summary>
    [Fact]
    public void ForPaymentLink_NeverEqualsAKeyOfARefund()
    {
        Assert.NotEqual(AdyenRequestIds.ForPaymentLink("same"), AdyenRequestIds.ForRefund("same"));
    }

    /// <summary>A blank refund id is refused, since it would protect nothing.</summary>
    /// <param name="refundId">The id.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ForRefund_RefusesABlankId(string refundId)
    {
        Assert.Throws<ArgumentException>(() => AdyenRequestIds.ForRefund(refundId));
    }

    /// <summary>The store key of a payment reference is made of letters, digits and colons only, whatever the order number holds, and differs per order number.</summary>
    [Fact]
    public void KeyFor_IsAValidStoreKeyForAnyReference()
    {
        var key = AdyenPaymentReferences.KeyFor("INV/2026 #1 éè");

        Assert.Matches("^[a-z0-9:]{1,200}$", key);
        Assert.NotEqual(key, AdyenPaymentReferences.KeyFor("INV/2026 #2 éè"));
        Assert.Equal(key, AdyenPaymentReferences.KeyFor("INV/2026 #1 éè"));
    }

    /// <summary>A blank merchant reference has no store key.</summary>
    [Fact]
    public void KeyFor_RefusesABlankReference()
    {
        Assert.Throws<ArgumentException>(() => AdyenPaymentReferences.KeyFor(" "));
    }
}
