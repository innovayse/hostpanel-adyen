using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// The admin's Test connection: the API credential behind the key is read from the Management API and the answer is a fixed sentence.
/// </summary>
public sealed class AdyenConnectionStatusTests
{
    /// <summary>
    /// The path of the credential call in the Management API.
    /// </summary>
    private const string MePath = "/v3/me";

    /// <summary>
    /// Runs the check on a gateway.
    /// </summary>
    /// <param name="harness">The gateway under test.</param>
    /// <returns>The report.</returns>
    private static Task<PluginStatusReport> CheckAsync(GatewayHarness harness)
    {
        return ((IPluginStatus)harness.Gateway).GetStatusAsync(CancellationToken.None);
    }

    /// <summary>
    /// A key Adyen accepts, with an HMAC key saved, is healthy; the call goes to the Management API host of the mode with the key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAnAcceptedKey_IsHealthy()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MePath, HttpStatusCode.OK, "{\"id\":\"ID123\"}");

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal("management-test.adyen.com", request.Host);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
    }

    /// <summary>
    /// Without an HMAC key the plugin works but cannot verify webhooks, which is worth a warning.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WithoutAnHmacKey_IsDegraded()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.TestHmacKey] = null });
        harness.Handler.Reply(HttpMethod.Get, MePath, HttpStatusCode.OK, "{\"id\":\"ID123\"}");

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Degraded, report.Health);
    }

    /// <summary>
    /// A key Adyen refuses is unavailable, a key without the Management API role is degraded, and the report never repeats a key.
    /// </summary>
    /// <param name="status">The HTTP status Adyen answers.</param>
    /// <param name="health">The expected health.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, PluginHealth.Unavailable)]
    [InlineData(HttpStatusCode.Forbidden, PluginHealth.Degraded)]
    [InlineData(HttpStatusCode.InternalServerError, PluginHealth.Unavailable)]
    public async Task GetStatusAsync_ForARefusal_ReportsAFixedSentence(HttpStatusCode status, PluginHealth health)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MePath, status, "{\"message\":\"SECRET-DETAIL\"}");

        var report = await CheckAsync(harness);

        Assert.Equal(health, report.Health);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, report.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-DETAIL", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    /// A missing key is reported without any call to Adyen.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAMissingKey_IsUnavailableWithoutACall()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [AdyenConfigKeys.TestApiKey] = null });

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Empty(harness.Handler.Requests);
    }
}
