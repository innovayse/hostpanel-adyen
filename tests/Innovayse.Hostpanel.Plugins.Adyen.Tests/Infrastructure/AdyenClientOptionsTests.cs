using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Infrastructure;

/// <summary>What the client options accept, and the endpoint each environment gets.</summary>
public sealed class AdyenClientOptionsTests
{
    /// <summary>Test mode uses the one test host and needs no prefix, and ignores a prefix it is given.</summary>
    [Fact]
    public void BaseAddress_InTestModeIsTheTestHost()
    {
        var options = new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, "Acme", "ignored");

        Assert.Equal("https://checkout-test.adyen.com/v71", AdyenEndpoints.BaseAddress(options));
        Assert.Null(options.LiveUrlPrefix);
    }

    /// <summary>Live mode builds the live host from the prefix.</summary>
    [Fact]
    public void BaseAddress_InLiveModeIsBuiltFromThePrefix()
    {
        var options = new AdyenClientOptions(AdyenMode.Live, GatewayHarness.LiveApiKey, "Acme", GatewayHarness.LiveUrlPrefix);

        Assert.Equal("https://1797a841fbb37ca7-acme-checkout-live.adyenpayments.com/checkout/v71", AdyenEndpoints.BaseAddress(options));
    }

    /// <summary>Live mode without a usable prefix is refused when the options are built, and the message never holds the key or the prefix.</summary>
    /// <param name="prefix">The prefix.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("evil.example/x")]
    [InlineData("a@b")]
    public void Constructor_RefusesALivePrefixThatCouldChangeTheHost(string? prefix)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new AdyenClientOptions(AdyenMode.Live, GatewayHarness.LiveApiKey, "Acme", prefix));

        Assert.Contains(AdyenConfigKeys.LiveUrlPrefix, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.LiveApiKey, error.Message, StringComparison.Ordinal);
    }

    /// <summary>A key that cannot be sent as a header value is refused, and the message names the setting and not the key.</summary>
    [Fact]
    public void Constructor_RefusesAKeyThatCannotBeSent()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new AdyenClientOptions(AdyenMode.Test, "bad key\r\nX-Evil: 1", "Acme", null));

        Assert.Contains(AdyenConfigKeys.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("X-Evil", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A blank merchant account is refused.</summary>
    [Fact]
    public void Constructor_RefusesABlankMerchantAccount()
    {
        Assert.ThrowsAny<ArgumentException>(() => new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, " ", null));
    }

    /// <summary>The options print no key, wherever they are written to.</summary>
    [Fact]
    public void ToString_DoesNotPrintTheKey()
    {
        var options = new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, "Acme", null);

        Assert.DoesNotContain(GatewayHarness.TestApiKey, options.ToString(), StringComparison.Ordinal);
    }
}
