using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>Reading the state of a payment: what counts as paid, declined or still open, and what is only ever pending.</summary>
public sealed class AdyenGetStatusTests
{
    /// <summary>Builds a harness whose fake Adyen answers the sample link with the given JSON.</summary>
    /// <param name="answer">The JSON the read answers.</param>
    /// <param name="overrides">Settings to replace.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessAnswering(string answer, IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var harness = new GatewayHarness(overrides);
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, answer);
        return harness;
    }

    /// <summary>A completed or paid link is paid, with the link id, the amount and the numeric currency the host compares with the invoice.</summary>
    /// <param name="status">The Adyen status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("completed")]
    [InlineData("paid")]
    public async Task GetStatusAsync_ReportsACompletedLinkAsPaid(string status)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(status));

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(AdyenSamples.LinkId, result.TransactionId);
        Assert.Equal(1050, result.AmountMinor);
        Assert.Equal("978", result.Currency);
        Assert.Equal(status, result.RawStatus);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>A zero decimal currency is reported to the minor unit without any scaling.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAZeroDecimalAmountAsIs()
    {
        var harness = HarnessAnswering(AdyenSamples.Link(amountJson: "1500", currency: "JPY"));

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(1500, result.AmountMinor);
        Assert.Equal("392", result.Currency);
    }

    /// <summary>The largest amount a long holds is reported exactly.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsTheLargestAmountExactly()
    {
        var harness = HarnessAnswering(AdyenSamples.Link(amountJson: "9223372036854775807"));

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(long.MaxValue, result.AmountMinor);
    }

    /// <summary>A link still open, being paid, or in a state nobody knows is pending, and a status word that is not a plain word is never paid.</summary>
    /// <param name="status">The Adyen status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("active")]
    [InlineData("paymentPending")]
    [InlineData("something_new")]
    [InlineData("active,completed")]
    [InlineData("5")]
    [InlineData("")]
    public async Task GetStatusAsync_ReportsAnOpenLinkAsPending(string status)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(status));

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Null(result.AmountMinor);
    }

    /// <summary>An expired link is declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAnExpiredLinkAsDeclined()
    {
        var harness = HarnessAnswering(AdyenSamples.Link("expired"));

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Null(result.TransactionId);
    }

    /// <summary>A completed answer that is not the link that was asked for, has no known currency or has no positive whole amount is pending, with a warning, and credits nothing.</summary>
    /// <param name="id">The link id in the answer.</param>
    /// <param name="currency">The currency in the answer.</param>
    /// <param name="amountJson">The JSON text of the amount value.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("PLOTHER", "EUR", "1050")]
    [InlineData(AdyenSamples.LinkId, "XXX", "1050")]
    [InlineData(AdyenSamples.LinkId, "", "1050")]
    [InlineData(AdyenSamples.LinkId, "EUR", "0")]
    [InlineData(AdyenSamples.LinkId, "EUR", "-1050")]
    [InlineData(AdyenSamples.LinkId, "EUR", "1050.5")]
    [InlineData(AdyenSamples.LinkId, "EUR", "\"1050\"")]
    [InlineData(AdyenSamples.LinkId, "EUR", "9223372036854775808")]
    [InlineData(AdyenSamples.LinkId, "EUR", "null")]
    public async Task GetStatusAsync_KeepsACompletedAnswerThatDoesNotCheckOutPending(string id, string currency, string amountJson)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(id: id, currency: currency, amountJson: amountJson));

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Null(result.AmountMinor);
        Assert.Null(result.Currency);
        var warning = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(AdyenSamples.LinkId, warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, warning.Message, StringComparison.Ordinal);
    }

    /// <summary>A completed answer with no amount at all is pending, with a warning.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_KeepsACompletedAnswerWithoutAnAmountPending()
    {
        var harness = HarnessAnswering("{\"id\":\"" + AdyenSamples.LinkId + "\",\"status\":\"completed\"}");

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Equal(LogLevel.Warning, Assert.Single(harness.Logger.Entries).Level);
    }

    /// <summary>A link Adyen does not know is declined, like a payment that never completed, when the other environment does not know it either or is not set up.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAnUnknownLinkAsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error("905"));

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Equal("905", result.RawStatus);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>A link unknown to the environment of the mode but known to the other is a setup mistake that is raised, not a payment that never completed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesALinkThatExistsInTheOtherMode()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Contains("live mode", error.Message, StringComparison.Ordinal);
        Assert.Contains("test mode", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.LiveApiKey, error.Message, StringComparison.Ordinal);
    }

    /// <summary>A link unknown to both environments is declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_DeclinesALinkBothEnvironmentsDoNotKnow()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());

        var result = await harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Equal(2, harness.Handler.Requests.Count);
    }

    /// <summary>When the look in the other environment is refused for another reason, the question was not answered and it is raised.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesAnOtherModeLookThatWasRefused()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.Unauthorized, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(HttpStatusCode.Unauthorized, error.HttpStatus);
    }

    /// <summary>Every refusal other than a missing link, and an outage, is raised and never read as a state, so the host asks again.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetStatusAsync_RaisesEveryOtherFailure(HttpStatusCode status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, status, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(status, error.HttpStatus);
    }

    /// <summary>A timeout is raised, never read as a state.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesATimeout()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new TaskCanceledException("timed out"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Null(error.HttpStatus);
    }

    /// <summary>A blank link id is refused before any call.</summary>
    /// <param name="id">The id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task GetStatusAsync_RefusesABlankId(string id)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.GetStatusAsync(id, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
