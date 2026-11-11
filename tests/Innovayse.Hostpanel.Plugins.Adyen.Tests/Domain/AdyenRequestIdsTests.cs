using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The idempotency keys Adyen deduplicates by.
/// </summary>
public sealed class AdyenRequestIdsTests
{
    /// <summary>
    /// The longest idempotency key Adyen accepts.
    /// </summary>
    private const int MaxKeyLength = 64;

    /// <summary>
    /// The key of a create call is the same for the same body and differs when the body differs.
    /// </summary>
    [Fact]
    public void ForPaymentLink_OneBody_GivesOneKeyAndAnotherBodyAnotherKey()
    {
        var first = AdyenRequestIds.ForPaymentLink("{\"amount\":1}");

        Assert.Equal(first, AdyenRequestIds.ForPaymentLink("{\"amount\":1}"));
        Assert.NotEqual(first, AdyenRequestIds.ForPaymentLink("{\"amount\":2}"));
    }

    /// <summary>
    /// A key fits the 64 characters Adyen accepts, exactly.
    /// </summary>
    [Fact]
    public void ForPaymentLink_AnyBody_FitsTheLengthAdyenAccepts()
    {
        Assert.Equal(MaxKeyLength, AdyenRequestIds.ForPaymentLink("{}").Length);
        Assert.Equal(MaxKeyLength, AdyenRequestIds.ForRefund("refund-1").Length);
        Assert.Equal(MaxKeyLength, AdyenRequestIds.ForRefund().Length);
    }

    /// <summary>
    /// The key of a refund is the same for the same host refund id and new for another, even when the ids share a long
    /// beginning.
    /// </summary>
    [Fact]
    public void ForRefund_OneRefundId_GivesOneKeyAndAnotherIdAnotherKey()
    {
        var shared = new string('a', 60);
        var first = AdyenRequestIds.ForRefund(shared + "1");

        Assert.Equal(first, AdyenRequestIds.ForRefund(shared + "1"));
        Assert.NotEqual(first, AdyenRequestIds.ForRefund(shared + "2"));
    }

    /// <summary>
    /// A refund without an id gets a new key every time, since two refunds of one amount are both legitimate.
    /// </summary>
    [Fact]
    public void ForRefund_NoRefundId_IsNewEveryTime()
    {
        Assert.NotEqual(AdyenRequestIds.ForRefund(), AdyenRequestIds.ForRefund());
    }

    /// <summary>
    /// A link key and a refund key never coincide, whatever text they are built from.
    /// </summary>
    [Fact]
    public void ForPaymentLink_TheSameTextAsARefundId_IsAnotherKey()
    {
        Assert.NotEqual(AdyenRequestIds.ForPaymentLink("same"), AdyenRequestIds.ForRefund("same"));
    }

    /// <summary>
    /// A blank refund id is refused, since it would protect nothing.
    /// </summary>
    /// <param name="refundId">The id.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ForRefund_ABlankRefundId_IsRefused(string refundId)
    {
        Assert.Throws<ArgumentException>(() => AdyenRequestIds.ForRefund(refundId));
    }
}
