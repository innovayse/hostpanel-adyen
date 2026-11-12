using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// The settings: the two environments stay apart, a half set up plugin fails before any call, and no message holds a
/// secret.
/// </summary>
public sealed class AdyenConfigurationTests
{
    /// <summary>
    /// Makes the fake Adyen answer a completed link on the test path.
    /// </summary>
    /// <param name="harness">The harness.</param>
    private static void AnswerOnTest(GatewayHarness harness)
    {
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link());
    }

    /// <summary>
    /// Reads the status of the sample link through the gateway of a harness.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <returns>A task that completes when the read is done.</returns>
    private static Task ReadStatusAsync(GatewayHarness harness)
    {
        return harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);
    }

    /// <summary>
    /// An empty mode setting means test, so a half set up plugin moves no real money.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnEmptyMode_CallsTheTestEnvironment()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, null)));
        AnswerOnTest(harness);

        await ReadStatusAsync(harness);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal("checkout-test.adyen.com", request.Host);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
    }

    /// <summary>
    /// A mode that is neither the word test nor the word live, in lower case as the setting offers them, is refused
    /// before any call, so a typo cannot reach live money.
    /// </summary>
    /// <param name="mode">The mode setting.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("prod")]
    [InlineData("production")]
    [InlineData("1")]
    [InlineData("LIVE")]
    [InlineData("Test")]
    public async Task GetStatusAsync_AnUnknownMode_IsRefusedBeforeAnyCall(string mode)
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, mode)));

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => ReadStatusAsync(harness));

        Assert.Equal(AdyenFailureKind.SettingInvalid, error.Kind);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// With both environments set up, test mode calls only the test host with only the test key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TestModeWithBothEnvironmentsSetUp_NeverTouchesTheLiveHostOrKey()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        AnswerOnTest(harness);

        await ReadStatusAsync(harness);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal("checkout-test.adyen.com", request.Host);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
    }

    /// <summary>
    /// With both environments set up, live mode calls only the live host, built from the prefix, with the live key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_LiveModeWithBothEnvironmentsSetUp_CallsOnlyTheLiveHostWithTheLiveKey()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "live")));
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        await ReadStatusAsync(harness);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal(AdyenSamples.LiveHost, request.Host);
        Assert.Equal(GatewayHarness.LiveApiKey, request.Headers["X-API-Key"]);
    }

    /// <summary>
    /// The mode is read without regard to the spaces a pasted value carries.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TheModeWithSpaces_IsRead()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "  live ")));
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        await ReadStatusAsync(harness);

        Assert.Equal(AdyenSamples.LiveHost, Assert.Single(harness.Handler.Requests).Host);
    }

    /// <summary>
    /// Live mode without any one of its settings is refused before any call, and the message names it.
    /// </summary>
    /// <param name="missing">The live setting that is missing.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenConfigKeys.LiveApiKey)]
    [InlineData(AdyenConfigKeys.LiveMerchantAccount)]
    [InlineData(AdyenConfigKeys.LiveUrlPrefix)]
    public async Task GetStatusAsync_LiveModeWithoutASetting_IsRefusedBeforeAnyCall(string missing)
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "live"), (missing, null)));

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => ReadStatusAsync(harness));

        Assert.Equal(AdyenFailureKind.SettingMissing, error.Kind);
        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A live URL prefix that could change the host is refused before any call.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("evil.example")]
    [InlineData("a/b")]
    [InlineData("a@evil.example")]
    public async Task GetStatusAsync_LiveModeWithAPrefixThatCouldChangeTheHost_IsRefusedBeforeAnyCall(string prefix)
    {
        var overrides = GatewayHarness.LiveWith(
            (AdyenConfigKeys.Mode, "live"), (AdyenConfigKeys.LiveUrlPrefix, prefix));
        var harness = new GatewayHarness(overrides);

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => ReadStatusAsync(harness));

        Assert.Equal(AdyenFailureKind.SettingInvalid, error.Kind);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// Test mode without its key or merchant account is refused before any call.
    /// </summary>
    /// <param name="missing">The test setting that is missing.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenConfigKeys.TestApiKey)]
    [InlineData(AdyenConfigKeys.TestMerchantAccount)]
    public async Task GetStatusAsync_TestModeWithoutASetting_IsRefusedBeforeAnyCall(string missing)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [missing] = null });

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => ReadStatusAsync(harness));

        Assert.Equal(AdyenFailureKind.SettingMissing, error.Kind);
        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// The same key saved for both environments is refused before any call, since the two could not be told apart, and
    /// the message names the settings and not the key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TheSameKeyForBothModes_IsRefusedBeforeAnyCall()
    {
        var harness = new GatewayHarness(
            GatewayHarness.LiveWith((AdyenConfigKeys.LiveApiKey, $"  {GatewayHarness.TestApiKey} ")));

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => ReadStatusAsync(harness));

        Assert.Equal(AdyenFailureKind.SameKeyForBothModes, error.Kind);
        Assert.Contains(AdyenConfigKeys.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.Contains(AdyenConfigKeys.LiveApiKey, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A key that cannot be sent as a header is refused before any call and never appears in the message.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AKeyThatCannotBeSent_IsRefusedBeforeAnyCall()
    {
        const string bad = "AQE key with spaces";
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.TestApiKey] = bad });

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => ReadStatusAsync(harness));

        Assert.Equal(AdyenFailureKind.SettingInvalid, error.Kind);
        Assert.DoesNotContain(bad, error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// Spaces a pasted key often carries are trimmed before it is used.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ASettingWithSpaces_IsTrimmed()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?>
        {
            [AdyenConfigKeys.TestApiKey] = $"  {GatewayHarness.TestApiKey}  ",
        });
        AnswerOnTest(harness);

        await ReadStatusAsync(harness);

        Assert.Equal(GatewayHarness.TestApiKey, Assert.Single(harness.Handler.Requests).Headers["X-API-Key"]);
    }

    /// <summary>
    /// The currency setting defaults to euros and names the numeric code the host compares with an invoice.
    /// </summary>
    /// <param name="setting">The currency setting; <see langword="null"/> for none.</param>
    /// <param name="numeric">The expected numeric code.</param>
    [Theory]
    [InlineData(null, "978")]
    [InlineData("EUR", "978")]
    [InlineData("usd", "840")]
    [InlineData(" JPY ", "392")]
    public void CurrencyCode_TheSetting_IsItsNumericCode(string? setting, string numeric)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.Currency] = setting });

        Assert.Equal(numeric, harness.Gateway.CurrencyCode);
    }

    /// <summary>
    /// A currency the plugin does not charge in is refused.
    /// </summary>
    /// <param name="setting">The currency setting.</param>
    [Theory]
    [InlineData("XXX")]
    [InlineData("IDR")]
    public void CurrencyCode_ACurrencyTheListDoesNotHold_IsRefused(string setting)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.Currency] = setting });

        var error = Assert.Throws<AdyenRefusalException>(() => harness.Gateway.CurrencyCode);

        Assert.Equal(AdyenFailureKind.UnsupportedCurrency, error.Kind);
    }
}
