using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The HMAC signature of a webhook notification item.
/// </summary>
public sealed class AdyenWebhookSignatureTests
{
    /// <summary>
    /// The HMAC key of the test vector in Adyen's webhook documentation.
    /// </summary>
    private const string DocumentedKey = "44782DEF547AAA06C910C43932B1EB0C71FC68D9D0C057550C48EC2ACF6BA056";

    /// <summary>
    /// The signature Adyen's documentation gives for the data
    /// <c>7914073381342284::TestMerchant:TestPayment-1407325143704:1130:EUR:AUTHORISATION:true</c> under that key.
    /// </summary>
    private const string DocumentedSignature = "coqCmt/IZ4E3CzPvMY8zTjQVL5hYJUiBRg8UU+iCWo0=";

    /// <summary>
    /// Builds the item of the documented test vector, with a signature and a merchant reference of choice.
    /// </summary>
    /// <param name="signature">The signature the item carries.</param>
    /// <param name="reference">The merchant reference.</param>
    /// <param name="success">The outcome.</param>
    /// <returns>The item.</returns>
    private static AdyenNotification Vector(
        string? signature = DocumentedSignature, string reference = "TestPayment-1407325143704", bool success = true)
    {
        return new AdyenNotification(
            false,
            "7914073381342284",
            null,
            "TestMerchant",
            reference,
            "1130",
            "EUR",
            "AUTHORISATION",
            success,
            signature);
    }

    /// <summary>
    /// The item of the vector Adyen documents is valid under the documented key. The test states the documented data
    /// and signature and does not compute either, so it holds the plugin to Adyen's scheme and not to itself.
    /// </summary>
    [Fact]
    public void IsValid_TheDocumentedTestVector_IsValid()
    {
        Assert.True(AdyenWebhookSignature.IsValid(Vector(), DocumentedKey));
    }

    /// <summary>
    /// The documented key is accepted in lower case as well, since it is hexadecimal.
    /// </summary>
    [Fact]
    public void IsValid_TheDocumentedKeyInLowerCase_IsValid()
    {
        Assert.True(AdyenWebhookSignature.IsValid(Vector(), DocumentedKey.ToLowerInvariant()));
    }

    /// <summary>
    /// A changed field, another key, a wrong or missing signature and an unusable key all make the item invalid.
    /// </summary>
    [Fact]
    public void IsValid_AnythingButTheDocumentedVector_IsInvalid()
    {
        Assert.False(AdyenWebhookSignature.IsValid(Vector(reference: "TestPayment-OTHER"), DocumentedKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector(success: false), DocumentedKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector(), GatewayHarness.LiveHmacKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector("c2lnbmF0dXJl"), DocumentedKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector(DocumentedSignature + "A"), DocumentedKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector(null), DocumentedKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector(string.Empty), DocumentedKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector(), "not-hex"));
    }

    /// <summary>
    /// A colon or a backslash inside a field is escaped, so an item whose field holds one is valid under the escaped
    /// data, which the helper of the tests writes out field by field.
    /// </summary>
    [Fact]
    public void IsValid_AFieldWithAColonAndABackslash_IsValidUnderTheEscapedData()
    {
        var signature = AdyenSamples.Sign(
            DocumentedKey,
            "7914073381342284",
            string.Empty,
            "TestMerchant",
            "A:B\\C",
            "1130",
            "EUR",
            "AUTHORISATION",
            "true");

        Assert.True(AdyenWebhookSignature.IsValid(Vector(signature, "A:B\\C"), DocumentedKey));
        Assert.False(AdyenWebhookSignature.IsValid(Vector(signature, "A:B:C"), DocumentedKey));
    }

    /// <summary>
    /// A key is well formed when it is not empty and holds an even number of hexadecimal digits.
    /// </summary>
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
    public void IsWellFormedKey_AKey_IsCheckedForItsShape(string? key, bool expected)
    {
        Assert.Equal(expected, AdyenWebhookSignature.IsWellFormedKey(key));
    }
}
