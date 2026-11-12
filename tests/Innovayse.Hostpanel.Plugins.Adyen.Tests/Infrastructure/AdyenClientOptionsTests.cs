using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Infrastructure;

/// <summary>
/// What the client options accept, the endpoint each environment gets, and the keys of the settings.
/// </summary>
public sealed class AdyenClientOptionsTests
{
    /// <summary>
    /// Test mode uses the one test host and needs no prefix, and ignores a prefix it is given.
    /// </summary>
    [Fact]
    public void BaseAddress_TestMode_IsTheTestHost()
    {
        var options = new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, "Acme", "ignored");

        Assert.Equal("https://checkout-test.adyen.com/v71", AdyenEndpoints.BaseAddress(options));
        Assert.Null(options.LiveUrlPrefix);
    }

    /// <summary>
    /// Live mode builds the live host from the prefix.
    /// </summary>
    [Fact]
    public void BaseAddress_LiveMode_IsBuiltFromThePrefix()
    {
        var options = new AdyenClientOptions(
            AdyenMode.Live, GatewayHarness.LiveApiKey, "Acme", GatewayHarness.LiveUrlPrefix);

        Assert.Equal(
            "https://1797a841fbb37ca7-acme-checkout-live.adyenpayments.com/checkout/v71",
            AdyenEndpoints.BaseAddress(options));
    }

    /// <summary>
    /// Live mode without a usable prefix is refused when the options are built, and the message never holds the key.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("evil.example/x")]
    [InlineData("a@b")]
    public void Constructor_LiveModeWithAPrefixThatCouldChangeTheHost_IsRefused(string? prefix)
    {
        var error = Assert.Throws<AdyenRefusalException>(
            () => new AdyenClientOptions(AdyenMode.Live, GatewayHarness.LiveApiKey, "Acme", prefix));

        Assert.Equal(AdyenFailureKind.SettingInvalid, error.Kind);
        Assert.Contains(AdyenConfigKeys.LiveUrlPrefix, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.LiveApiKey, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A key that cannot be sent as a header value is refused, and the message names the setting and not the key.
    /// </summary>
    [Fact]
    public void Constructor_AKeyThatCannotBeSent_IsRefused()
    {
        var error = Assert.Throws<AdyenRefusalException>(
            () => new AdyenClientOptions(AdyenMode.Test, "bad key\r\nX-Evil: 1", "Acme", null));

        Assert.Equal(AdyenFailureKind.SettingInvalid, error.Kind);
        Assert.Contains(AdyenConfigKeys.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("X-Evil", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A blank merchant account is refused.
    /// </summary>
    [Fact]
    public void Constructor_ABlankMerchantAccount_IsRefused()
    {
        Assert.ThrowsAny<ArgumentException>(
            () => new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, " ", null));
    }

    /// <summary>
    /// The options print no key, wherever they are written to.
    /// </summary>
    [Fact]
    public void ToString_TheOptions_DoNotPrintTheKey()
    {
        var options = new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, "Acme", null);

        Assert.DoesNotContain(GatewayHarness.TestApiKey, options.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The keys of the two modes are the test keys and the live keys, never mixed.
    /// </summary>
    [Fact]
    public void For_EachMode_GivesItsOwnThreeKeys()
    {
        var test = AdyenConfigKeys.For(AdyenMode.Test);
        var live = AdyenConfigKeys.For(AdyenMode.Live);

        Assert.Equal(
            new[] { "test_api_key", "test_merchant_account", "test_hmac_key" },
            new[] { test.ApiKey, test.MerchantAccount, test.HmacKey });
        Assert.Equal(
            new[] { "live_api_key", "live_merchant_account", "live_hmac_key" },
            new[] { live.ApiKey, live.MerchantAccount, live.HmacKey });
    }

    /// <summary>
    /// A mode that is not defined has no keys.
    /// </summary>
    [Fact]
    public void For_AnUndefinedMode_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AdyenConfigKeys.For((AdyenMode)0));
    }
}
