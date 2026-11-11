using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>The settings: the two environments stay apart, a half set up plugin fails before any call, and no message holds a secret.</summary>
public sealed class AdyenConfigurationTests
{
    /// <summary>Makes the fake Adyen answer a completed link on the test path.</summary>
    /// <param name="harness">The harness.</param>
    private static void AnswerOnTest(GatewayHarness harness)
    {
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link());
    }

    /// <summary>An empty mode setting means test, so a half set up plugin moves no real money.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task AnEmptyMode_MeansTest()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, null)));
        AnswerOnTest(harness);

        await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal("checkout-test.adyen.com", request.Host);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
    }

    /// <summary>A mode that is neither test nor live is refused before any call, so a typo cannot reach live money.</summary>
    /// <param name="mode">The mode setting.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("prod")]
    [InlineData("production")]
    [InlineData("1")]
    public async Task AnUnknownMode_IsRefusedBeforeAnyCall(string mode)
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, mode)));

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>With both environments set up, test mode calls only the test host with only the test key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task TestMode_NeverTouchesTheLiveHostOrKey()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        AnswerOnTest(harness);

        await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal("checkout-test.adyen.com", request.Host);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
    }

    /// <summary>With both environments set up, live mode calls only the live host, built from the prefix, with only the live key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LiveMode_CallsOnlyTheLiveHostWithTheLiveKey()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "live")));
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal(AdyenSamples.LiveHost, request.Host);
        Assert.Equal(GatewayHarness.LiveApiKey, request.Headers["X-API-Key"]);
    }

    /// <summary>The mode is read without regard to case or spaces.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task TheMode_IsReadWithoutRegardToCaseOrSpaces()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "  LIVE ")));
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(AdyenSamples.LiveHost, Assert.Single(harness.Handler.Requests).Host);
    }

    /// <summary>Live mode without any one of its settings is refused before any call, and the message names the missing setting.</summary>
    /// <param name="missing">The live setting that is missing.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenConfigKeys.LiveApiKey)]
    [InlineData(AdyenConfigKeys.LiveMerchantAccount)]
    [InlineData(AdyenConfigKeys.LiveUrlPrefix)]
    public async Task LiveMode_WithoutASetting_IsRefusedBeforeAnyCall(string missing)
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "live"), (missing, null)));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A live URL prefix that could change the host is refused before any call.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("evil.example")]
    [InlineData("a/b")]
    [InlineData("a@evil.example")]
    public async Task LiveMode_WithAPrefixThatCouldChangeTheHost_IsRefusedBeforeAnyCall(string prefix)
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "live"), (AdyenConfigKeys.LiveUrlPrefix, prefix)));

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>Test mode without its key or merchant account is refused before any call.</summary>
    /// <param name="missing">The test setting that is missing.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenConfigKeys.TestApiKey)]
    [InlineData(AdyenConfigKeys.TestMerchantAccount)]
    public async Task TestMode_WithoutASetting_IsRefusedBeforeAnyCall(string missing)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [missing] = null });

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The same key saved for both environments is refused before any call, since the two could not be told apart, and the message names the settings and not the key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task TheSameKeyForBothModes_IsRefusedBeforeAnyCall()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.LiveApiKey, $"  {GatewayHarness.TestApiKey} ")));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Contains(AdyenConfigKeys.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.Contains(AdyenConfigKeys.LiveApiKey, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A key that cannot be sent as a header is refused before any call and never appears in the message.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task AKeyThatCannotBeSent_IsRefusedBeforeAnyCall()
    {
        const string bad = "AQE key with spaces";
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.TestApiKey] = bad });

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.DoesNotContain(bad, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>Spaces a pasted key or merchant account often carries are trimmed before they are used.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Settings_AreTrimmed()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?>
        {
            [AdyenConfigKeys.TestApiKey] = $"  {GatewayHarness.TestApiKey}  ",
        });
        AnswerOnTest(harness);

        await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayHarness.TestApiKey, Assert.Single(harness.Handler.Requests).Headers["X-API-Key"]);
    }

    /// <summary>The currency setting defaults to euros and names the numeric code the host compares with an invoice.</summary>
    /// <param name="setting">The currency setting; <see langword="null"/> for none.</param>
    /// <param name="numeric">The expected numeric code.</param>
    [Theory]
    [InlineData(null, "978")]
    [InlineData("EUR", "978")]
    [InlineData("usd", "840")]
    [InlineData(" JPY ", "392")]
    public void CurrencyCode_IsTheNumericCodeOfTheSetting(string? setting, string numeric)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.Currency] = setting });

        Assert.Equal(numeric, harness.Gateway.CurrencyCode);
    }

    /// <summary>A currency the plugin does not charge in is refused.</summary>
    /// <param name="setting">The currency setting.</param>
    [Theory]
    [InlineData("XXX")]
    [InlineData("IDR")]
    public void CurrencyCode_RefusesACurrencyTheListDoesNotHold(string setting)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.Currency] = setting });

        Assert.Throws<InvalidOperationException>(() => harness.Gateway.CurrencyCode);
    }
}
