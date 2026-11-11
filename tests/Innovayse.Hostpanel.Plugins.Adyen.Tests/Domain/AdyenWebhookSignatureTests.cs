using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>The HMAC signature of a webhook notification item.</summary>
public sealed class AdyenWebhookSignatureTests
{
    /// <summary>Builds a notification item for the sample payment, with the given signature.</summary>
    /// <param name="signature">The signature the item carries.</param>
    /// <param name="reference">The merchant reference.</param>
    /// <returns>The item.</returns>
    private static AdyenNotification ItemWith(string? signature, string reference = AdyenSamples.Reference)
    {
        return new AdyenNotification(
            false,
            AdyenSamples.PspReference,
            null,
            GatewayHarness.TestMerchantAccount,
            reference,
            "1050",
            "EUR",
            "AUTHORISATION",
            true,
            signature);
    }

    /// <summary>The computed signature equals the one written out field by field from the documented scheme.</summary>
    [Fact]
    public void Compute_FollowsTheDocumentedScheme()
    {
        var expected = AdyenSamples.Sign(
            GatewayHarness.TestHmacKey,
            AdyenSamples.PspReference,
            string.Empty,
            GatewayHarness.TestMerchantAccount,
            AdyenSamples.Reference,
            "1050",
            "EUR",
            "AUTHORISATION",
            "true");

        Assert.Equal(expected, AdyenWebhookSignature.Compute(ItemWith(null), GatewayHarness.TestHmacKey));
    }

    /// <summary>A colon or a backslash inside a field is escaped, so two different items cannot sign alike.</summary>
    [Fact]
    public void Compute_EscapesColonsAndBackslashes()
    {
        var expected = AdyenSamples.Sign(
            GatewayHarness.TestHmacKey,
            AdyenSamples.PspReference,
            string.Empty,
            GatewayHarness.TestMerchantAccount,
            "A:B\\C",
            "1050",
            "EUR",
            "AUTHORISATION",
            "true");

        Assert.Equal(expected, AdyenWebhookSignature.Compute(ItemWith(null, "A:B\\C"), GatewayHarness.TestHmacKey));
        Assert.NotEqual(
            AdyenWebhookSignature.Compute(ItemWith(null, "A:B"), GatewayHarness.TestHmacKey),
            AdyenWebhookSignature.Compute(ItemWith(null, "A\\:B"), GatewayHarness.TestHmacKey));
    }

    /// <summary>An item carrying the signature of its own fields is valid.</summary>
    [Fact]
    public void IsValid_AcceptsTheCorrectSignature()
    {
        var signature = AdyenWebhookSignature.Compute(ItemWith(null), GatewayHarness.TestHmacKey);

        Assert.True(AdyenWebhookSignature.IsValid(ItemWith(signature), GatewayHarness.TestHmacKey));
    }

    /// <summary>A changed field, a signature made with another key, a wrong or missing signature and a key that is not hexadecimal all make an item invalid.</summary>
    [Fact]
    public void IsValid_RefusesEverythingElse()
    {
        var signature = AdyenWebhookSignature.Compute(ItemWith(null), GatewayHarness.TestHmacKey);

        Assert.False(AdyenWebhookSignature.IsValid(ItemWith(signature, "INV-OTHER"), GatewayHarness.TestHmacKey));
        Assert.False(AdyenWebhookSignature.IsValid(ItemWith(signature), GatewayHarness.LiveHmacKey));
        Assert.False(AdyenWebhookSignature.IsValid(ItemWith("c2lnbmF0dXJl"), GatewayHarness.TestHmacKey));
        Assert.False(AdyenWebhookSignature.IsValid(ItemWith(null), GatewayHarness.TestHmacKey));
        Assert.False(AdyenWebhookSignature.IsValid(ItemWith(string.Empty), GatewayHarness.TestHmacKey));
        Assert.False(AdyenWebhookSignature.IsValid(ItemWith(signature), "not-hex"));
    }

    /// <summary>A key is well formed when it is not empty and holds an even number of hexadecimal digits.</summary>
    /// <param name="key">The key.</param>
    /// <param name="expected">Whether it is usable.</param>
    [Theory]
    [InlineData("44782DEF547AAA06", true)]
    [InlineData("44782def547aaa06", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("447", false)]
    [InlineData("44782DEF547AAA0G", false)]
    [InlineData("44 78", false)]
    public void IsWellFormedKey_ChecksTheShape(string? key, bool expected)
    {
        Assert.Equal(expected, AdyenWebhookSignature.IsWellFormedKey(key));
    }
}
