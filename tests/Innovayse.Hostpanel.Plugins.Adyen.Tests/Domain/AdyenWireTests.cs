using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>Reading Adyen's status words into enums, and writing them back.</summary>
public sealed class AdyenWireTests
{
    /// <summary>A status word is read in any case, and the camel case word of Adyen's JSON reads too.</summary>
    /// <param name="raw">The word.</param>
    /// <param name="expected">The name of the member it names.</param>
    [Theory]
    [InlineData("active", nameof(AdyenLinkStatus.Active))]
    [InlineData("COMPLETED", nameof(AdyenLinkStatus.Completed))]
    [InlineData("paymentPending", nameof(AdyenLinkStatus.PaymentPending))]
    [InlineData("Expired", nameof(AdyenLinkStatus.Expired))]
    [InlineData("paid", nameof(AdyenLinkStatus.Paid))]
    public void Parse_ReadsAWordInAnyCase(string raw, string expected)
    {
        Assert.Equal(expected, AdyenWire.Parse(raw, AdyenLinkStatus.Unknown).ToString());
    }

    /// <summary>A word that is missing, empty, numeric, a list or not a member answers the unknown member, and is never added up into another member.</summary>
    /// <param name="raw">The word.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("5")]
    [InlineData("active,expired")]
    [InlineData("active, expired")]
    [InlineData("active expired")]
    [InlineData("-1")]
    [InlineData("refused")]
    public void Parse_AnswersUnknownForAnythingItDoesNotUnderstand(string? raw)
    {
        Assert.Equal(AdyenLinkStatus.Unknown, AdyenWire.Parse(raw, AdyenLinkStatus.Unknown));
    }

    /// <summary>An event code in capitals reads into its member.</summary>
    [Fact]
    public void Parse_ReadsAnEventCode()
    {
        Assert.Equal(AdyenEventCode.Authorisation, AdyenWire.Parse("AUTHORISATION", AdyenEventCode.Unknown));
        Assert.Equal(AdyenEventCode.Unknown, AdyenWire.Parse("REFUND", AdyenEventCode.Unknown));
    }

    /// <summary>A member is written as the camel case word Adyen's JSON uses.</summary>
    [Fact]
    public void Word_WritesTheCamelCaseWord()
    {
        Assert.Equal("expired", AdyenWire.Word(AdyenLinkStatus.Expired));
        Assert.Equal("paymentPending", AdyenWire.Word(AdyenLinkStatus.PaymentPending));
    }
}
