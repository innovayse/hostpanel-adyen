using System.Net;
using Hostpanel.Sdk.Plugins.Endpoints;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// The events the host has no way to receive (refunds, cancellations, chargebacks, requests for information) are
/// acknowledged, write nothing and are logged, so the log is the record an operator can act on.
/// </summary>
public sealed class AdyenReportedEventTests
{
    /// <summary>
    /// Delivers a body to the gateway as the host would.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <param name="body">The request body.</param>
    /// <returns>The reply.</returns>
    private static Task<PluginReply> DeliverAsync(GatewayHarness harness, string body)
    {
        return harness.Gateway.HandleAsync(AdyenSamples.Delivery(body), CancellationToken.None);
    }

    /// <summary>
    /// A signed event of a reported kind is acknowledged and writes nothing, and is logged at the level that fits it.
    /// </summary>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The success text.</param>
    /// <param name="level">The level the log entry is expected at.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("REFUND", "true", LogLevel.Information)]
    [InlineData("REFUND", "false", LogLevel.Warning)]
    [InlineData("CANCELLATION", "true", LogLevel.Information)]
    [InlineData("CANCELLATION", "false", LogLevel.Warning)]
    [InlineData("CHARGEBACK", "true", LogLevel.Warning)]
    [InlineData("NOTIFICATION_OF_CHARGEBACK", "true", LogLevel.Warning)]
    [InlineData("REQUEST_FOR_INFORMATION", "true", LogLevel.Warning)]
    [InlineData("RECURRING_CONTRACT", "true", LogLevel.Information)]
    public async Task HandleAsync_AReportedEvent_IsAcknowledgedAndLogged(string eventCode, string success, LogLevel level)
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, AdyenSamples.Notification(eventCode: eventCode, success: success));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Empty(harness.Store.Values);
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(level, entry.Level);
        Assert.Contains(AdyenSamples.Reference, entry.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An event the plugin does not read, and a successful authorisation, are not reported.
    /// </summary>
    /// <param name="eventCode">The event code.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("CAPTURE")]
    [InlineData("AUTHORISATION")]
    public async Task HandleAsync_AnEventThatIsNotReported_LogsNothingAbout(string eventCode)
    {
        var harness = new GatewayHarness();

        await DeliverAsync(harness, AdyenSamples.Notification(eventCode: eventCode));

        Assert.DoesNotContain(harness.Logger.Entries, entry => entry.Message.Contains("notification arrived", StringComparison.Ordinal));
    }

    /// <summary>
    /// An event with no valid signature is refused before it can be logged as a report.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AReportedEventWithoutAValidSignature_IsRefusedAndNotReported()
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, AdyenSamples.Notification(eventCode: "CHARGEBACK", signature: "c2lnbg=="));

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.DoesNotContain(harness.Logger.Entries, entry => entry.Message.Contains("notification arrived", StringComparison.Ordinal));
    }
}
