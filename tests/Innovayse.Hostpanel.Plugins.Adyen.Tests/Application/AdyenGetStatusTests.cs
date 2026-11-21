using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// Reading the state of a payment: what counts as paid, declined or still open, and what is only ever pending.
/// </summary>
public sealed class AdyenGetStatusTests
{
    /// <summary>
    /// The warning written when a final answer does not check out, for the sample link.
    /// </summary>
    private const string UnusableWarning =
        "Adyen payment link PL1A2B3C4D5E6F7A8B reports a final state but its id, currency or amount does not check out,"
        + " so it is reported as pending";

    /// <summary>
    /// Builds a harness whose fake Adyen answers the sample link with the given JSON.
    /// </summary>
    /// <param name="answer">The JSON the read answers.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessAnswering(string answer)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, answer);
        return harness;
    }

    /// <summary>
    /// Reads the status of the sample link.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The status.</returns>
    private static Task<GatewayPaymentStatus> ReadAsync(GatewayHarness harness)
    {
        return harness.Gateway.GetStatusAsync(AdyenSamples.LinkId, CancellationToken.None);
    }

    /// <summary>
    /// A completed or paid link whose payment reference the webhook recorded is paid, with that reference as the
    /// transaction id, the amount and the numeric currency.
    /// </summary>
    /// <param name="status">The Adyen status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("completed")]
    [InlineData("paid")]
    public async Task GetStatusAsync_ACompletedLink_IsPaidWithTheAmountAndTheCurrency(string status)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(status));
        await harness.RecordPaymentReferenceAsync();

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(AdyenSamples.PspReference, result.TransactionId);
        Assert.Equal(1050, result.AmountMinor);
        Assert.Equal("978", result.Currency);
        Assert.Equal(status, result.RawStatus);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// A completed link whose payment reference the webhook has not recorded is still paid, with the link id as the
    /// transaction id and no warning, so an install without the webhook settles as before.
    /// </summary>
    /// <param name="status">The Adyen status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("completed")]
    [InlineData("paid")]
    public async Task GetStatusAsync_ACompletedLinkWithoutARecordedReference_IsPaidWithTheLinkId(string status)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(status));

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(AdyenSamples.LinkId, result.TransactionId);
        Assert.Equal(1050, result.AmountMinor);
        Assert.Equal(status, result.RawStatus);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// A zero decimal currency is reported to the minor unit without any scaling.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AZeroDecimalCurrency_IsReportedAsIs()
    {
        var harness = HarnessAnswering(AdyenSamples.Link(amountJson: "1500", currency: "JPY"));
        await harness.RecordPaymentReferenceAsync();

        var result = await ReadAsync(harness);

        Assert.Equal(1500, result.AmountMinor);
        Assert.Equal("392", result.Currency);
    }

    /// <summary>
    /// The largest amount a long holds is reported exactly.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TheLargestAmount_IsReportedExactly()
    {
        var harness = HarnessAnswering(AdyenSamples.Link(amountJson: "9223372036854775807"));
        await harness.RecordPaymentReferenceAsync();

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(long.MaxValue, result.AmountMinor);
    }

    /// <summary>
    /// A link still open, being paid, or in a state nobody knows is pending, and a status word that is not exactly a
    /// documented one is never paid.
    /// </summary>
    /// <param name="status">The Adyen status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("active")]
    [InlineData("paymentPending")]
    [InlineData("something_new")]
    [InlineData("active,completed")]
    [InlineData("COMPLETED")]
    [InlineData("5")]
    [InlineData("")]
    public async Task GetStatusAsync_AnOpenOrUnknownStatus_IsPending(string status)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(status));

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Null(result.AmountMinor);
    }

    /// <summary>
    /// The status text the host is given is the documented word of an open status, and the plugin's own word for any
    /// other, so what Adyen sent in a status that is not documented never reaches the host.
    /// </summary>
    /// <param name="status">The Adyen status word.</param>
    /// <param name="expected">The text the host is given.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("active", "active")]
    [InlineData("paymentPending", "paymentPending")]
    [InlineData("something_new", "unknown")]
    [InlineData("COMPLETED", "unknown")]
    [InlineData("a secret that Adyen should never have put here", "unknown")]
    public async Task GetStatusAsync_AnOpenOrUnknownStatus_GivesTheHostADocumentedWordOnly(
        string status, string expected)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(status));

        var result = await ReadAsync(harness);

        Assert.Equal(expected, result.RawStatus);
    }

    /// <summary>
    /// An expired link reports the documented word too.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnExpiredLink_GivesTheHostTheDocumentedWord()
    {
        var harness = HarnessAnswering(AdyenSamples.Link("expired"));

        var result = await ReadAsync(harness);

        Assert.Equal("expired", result.RawStatus);
    }

    /// <summary>
    /// An unknown link is declined with the error code Adyen gave when it is a short token, and with none when it is
    /// not, so a body that is not a code never reaches the host.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnUnknownLinkWithAnOddErrorCode_IsDeclinedWithNoText()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            AdyenSamples.TestLinkPath,
            HttpStatusCode.NotFound,
            AdyenSamples.Error(new string('9', 200)));

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Null(result.RawStatus);
    }

    /// <summary>
    /// An expired link that is the one asked for is declined.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnExpiredLink_IsDeclined()
    {
        var harness = HarnessAnswering(AdyenSamples.Link("expired"));

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Null(result.TransactionId);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// An expired answer for another link is not believed: it is pending, with a warning, and declines nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnExpiredAnswerForAnotherLink_IsPendingWithAWarning()
    {
        var harness = HarnessAnswering(AdyenSamples.Link("expired", id: "PLOTHER"));

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(UnusableWarning, entry.Message);
    }

    /// <summary>
    /// A completed answer that is not the link that was asked for, has no known currency or has no positive whole
    /// amount is pending, with a warning, and credits nothing.
    /// </summary>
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
    public async Task GetStatusAsync_ACompletedAnswerThatDoesNotCheckOut_IsPendingWithAWarning(
        string id, string currency, string amountJson)
    {
        var harness = HarnessAnswering(AdyenSamples.Link(id: id, currency: currency, amountJson: amountJson));

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Null(result.AmountMinor);
        Assert.Null(result.Currency);
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(UnusableWarning, entry.Message);
    }

    /// <summary>
    /// A completed answer with no amount at all is pending, with the same warning.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ACompletedAnswerWithoutAnAmount_IsPendingWithAWarning()
    {
        var harness = HarnessAnswering("{\"id\":\"" + AdyenSamples.LinkId + "\",\"status\":\"completed\"}");

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(UnusableWarning, entry.Message);
    }

    /// <summary>
    /// A link Adyen does not know is declined, like a payment that never completed, when no other mode is set up.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnUnknownLink_IsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error("905"));

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Equal("905", result.RawStatus);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>
    /// A link unknown to the environment of the mode but known to the other is a setup mistake that is raised, not a
    /// payment that never completed.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AUnknownLinkThatTheOtherModeKnows_IsRaised()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => ReadAsync(harness));

        Assert.Equal(AdyenFailureKind.OtherModeHasPayment, error.Kind);
        Assert.Contains("live mode", error.Message, StringComparison.Ordinal);
        Assert.Contains("test mode", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.LiveApiKey, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A link unknown to both environments is declined.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ALinkNeitherModeKnows_IsDeclined()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Equal(2, harness.Handler.Requests.Count);
    }

    /// <summary>
    /// When the other mode is not completely set up there is nothing to look in, so an unknown link is declined and not
    /// turned into an error by a setting that is missing in the other mode.
    /// </summary>
    /// <param name="brokenSetting">The setting of the other mode that is missing or unusable.</param>
    /// <param name="value">Its value; <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenConfigKeys.LiveMerchantAccount, null)]
    [InlineData(AdyenConfigKeys.LiveUrlPrefix, null)]
    [InlineData(AdyenConfigKeys.LiveUrlPrefix, "evil.example")]
    [InlineData(AdyenConfigKeys.LiveApiKey, "a key with spaces")]
    public async Task GetStatusAsync_AnUnknownLinkWhenTheOtherModeIsNotSetUp_IsDeclined(
        string brokenSetting, string? value)
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((brokenSetting, value)));
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());

        var result = await ReadAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>
    /// When the look in the other environment is refused for another reason, the question was not answered and it is
    /// raised.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TheOtherModeLookIsRefused_IsRaised()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.Unauthorized, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => ReadAsync(harness));

        Assert.Equal(HttpStatusCode.Unauthorized, error.HttpStatus);
    }

    /// <summary>
    /// Every refusal other than a missing link, and an outage, is raised and never read as a state, so the host asks
    /// again.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="kind">The name of the failure kind the status is told apart as.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, nameof(AdyenFailureKind.HttpStatus))]
    [InlineData(HttpStatusCode.Forbidden, nameof(AdyenFailureKind.HttpStatus))]
    [InlineData(HttpStatusCode.UnprocessableEntity, nameof(AdyenFailureKind.HttpStatus))]
    [InlineData(HttpStatusCode.TooManyRequests, nameof(AdyenFailureKind.RateLimited))]
    [InlineData(HttpStatusCode.InternalServerError, nameof(AdyenFailureKind.ServerError))]
    [InlineData(HttpStatusCode.ServiceUnavailable, nameof(AdyenFailureKind.ServerError))]
    public async Task GetStatusAsync_AnyOtherFailureStatus_IsRaised(HttpStatusCode status, string kind)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, status, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => ReadAsync(harness));

        Assert.Equal(status, error.HttpStatus);
        Assert.Equal(kind, error.Kind.ToString());
    }

    /// <summary>
    /// A 422 on the link read is raised with its status, so an unknown link that Adyen answers so is never a state.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnUnprocessableAnswer_IsRaisedAndNeverDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error("905"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => ReadAsync(harness));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.HttpStatus);
        Assert.Equal("905", error.ErrorCode);
    }

    /// <summary>
    /// A timeout is raised, never read as a state.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ATimeout_IsRaised()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new TaskCanceledException("timed out"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => ReadAsync(harness));

        Assert.Equal(AdyenFailureKind.Timeout, error.Kind);
    }

    /// <summary>
    /// A blank link id is refused before any call.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task GetStatusAsync_ABlankId_IsRefusedBeforeAnyCall(string id)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.GetStatusAsync(id, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
