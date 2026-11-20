using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// Reading Adyen's status words exactly as documented, and the one word the plugin sends.
/// </summary>
public sealed class AdyenWireTests
{
    /// <summary>
    /// A documented status word of a payment link reads into its status.
    /// </summary>
    /// <param name="raw">The word.</param>
    /// <param name="expected">The name of the status it names.</param>
    [Theory]
    [InlineData("active", nameof(AdyenLinkStatus.Active))]
    [InlineData("paymentPending", nameof(AdyenLinkStatus.PaymentPending))]
    [InlineData("expired", nameof(AdyenLinkStatus.Expired))]
    [InlineData("completed", nameof(AdyenLinkStatus.Completed))]
    [InlineData("paid", nameof(AdyenLinkStatus.Paid))]
    public void ReadLinkStatus_ADocumentedWord_ReadsItsStatus(string raw, string expected)
    {
        Assert.Equal(expected, AdyenWire.ReadLinkStatus(raw).ToString());
    }

    /// <summary>
    /// A word that is not exactly a documented one is unknown: another case, a number, a list, a space or nothing, so a
    /// list of two statuses is never added up into a third.
    /// </summary>
    /// <param name="raw">The word.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("5")]
    [InlineData("-1")]
    [InlineData("Active")]
    [InlineData("COMPLETED")]
    [InlineData("paymentpending")]
    [InlineData(" active")]
    [InlineData("active,expired")]
    [InlineData("active, expired")]
    [InlineData("active expired")]
    [InlineData("refused")]
    public void ReadLinkStatus_AWordThatIsNotExactlyDocumented_IsUnknown(string? raw)
    {
        Assert.Equal(AdyenLinkStatus.Unknown, AdyenWire.ReadLinkStatus(raw));
    }

    /// <summary>
    /// The authorisation event code in its documented capitals reads into the authorisation event.
    /// </summary>
    [Fact]
    public void ReadEventCode_AUTHORISATION_IsAnAuthorisation()
    {
        Assert.Equal(AdyenEventCode.Authorisation, AdyenWire.ReadEventCode("AUTHORISATION"));
    }

    /// <summary>
    /// Any other event code, in any case, is unknown.
    /// </summary>
    /// <param name="raw">The code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("authorisation")]
    [InlineData("Authorisation")]
    [InlineData("AUTHORISATION ")]
    [InlineData("CAPTURE")]
    public void ReadEventCode_AnyOtherCode_IsUnknown(string? raw)
    {
        Assert.Equal(AdyenEventCode.Unknown, AdyenWire.ReadEventCode(raw));
    }

    /// <summary>
    /// The documented word of an accepted refund request reads into received, and nothing else does.
    /// </summary>
    /// <param name="raw">The word.</param>
    /// <param name="expected">The name of the status it reads into.</param>
    [Theory]
    [InlineData("received", nameof(AdyenRefundStatus.Received))]
    [InlineData("Received", nameof(AdyenRefundStatus.Unknown))]
    [InlineData("pending", nameof(AdyenRefundStatus.Unknown))]
    [InlineData("", nameof(AdyenRefundStatus.Unknown))]
    [InlineData(null, nameof(AdyenRefundStatus.Unknown))]
    public void ReadRefundStatus_AWord_ReadsOnlyTheDocumentedOne(string? raw, string expected)
    {
        Assert.Equal(expected, AdyenWire.ReadRefundStatus(raw).ToString());
    }

    /// <summary>
    /// The word that expires a link is the documented lower case word, whatever the enum is called.
    /// </summary>
    [Fact]
    public void ExpiredWord_TheConstant_IsTheDocumentedLowerCaseWord()
    {
        Assert.Equal("expired", AdyenWire.ExpiredWord);
    }

    /// <summary>
    /// The word the host is given for a status is the documented word, or the plugin's own word for an unknown one.
    /// </summary>
    /// <param name="status">The name of the status.</param>
    /// <param name="expected">The word.</param>
    [Theory]
    [InlineData(nameof(AdyenLinkStatus.Active), "active")]
    [InlineData(nameof(AdyenLinkStatus.PaymentPending), "paymentPending")]
    [InlineData(nameof(AdyenLinkStatus.Expired), "expired")]
    [InlineData(nameof(AdyenLinkStatus.Completed), "completed")]
    [InlineData(nameof(AdyenLinkStatus.Paid), "paid")]
    [InlineData(nameof(AdyenLinkStatus.Unknown), "unknown")]
    public void WordOf_AStatus_IsItsDocumentedWord(string status, string expected)
    {
        Assert.Equal(expected, AdyenWire.WordOf(Enum.Parse<AdyenLinkStatus>(status)));
    }

    /// <summary>
    /// A word read from Adyen and written back is the same word for every documented status, and an undefined status
    /// has no word.
    /// </summary>
    [Fact]
    public void WordOf_ADocumentedWord_RoundTripsAndAnUndefinedStatusIsRefused()
    {
        foreach (var word in new[] { "active", "paymentPending", "expired", "completed", "paid" })
        {
            Assert.Equal(word, AdyenWire.WordOf(AdyenWire.ReadLinkStatus(word)));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => AdyenWire.WordOf((AdyenLinkStatus)0));
    }

    /// <summary>
    /// The refund, cancellation, chargeback and information codes are read, with their exact spelling.
    /// </summary>
    /// <param name="raw">The code as Adyen sends it.</param>
    /// <param name="expected">The event it names.</param>
    [Theory]
    [InlineData("REFUND", nameof(AdyenEventCode.Refund))]
    [InlineData("CANCELLATION", nameof(AdyenEventCode.Cancellation))]
    [InlineData("CHARGEBACK", nameof(AdyenEventCode.Chargeback))]
    [InlineData("NOTIFICATION_OF_CHARGEBACK", nameof(AdyenEventCode.NotificationOfChargeback))]
    [InlineData("REQUEST_FOR_INFORMATION", nameof(AdyenEventCode.RequestForInformation))]
    [InlineData("RECURRING_CONTRACT", nameof(AdyenEventCode.RecurringContract))]
    public void ReadEventCode_ADocumentedCode_ReadsItsEvent(string raw, string expected)
    {
        Assert.Equal(expected, AdyenWire.ReadEventCode(raw).ToString());
    }
}
