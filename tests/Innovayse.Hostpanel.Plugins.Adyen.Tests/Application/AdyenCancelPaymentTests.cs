using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// Cancelling an unpaid payment by expiring its link.
/// </summary>
public sealed class AdyenCancelPaymentTests
{
    /// <summary>
    /// Builds a harness whose fake Adyen answers the first read of the sample link with the given status.
    /// </summary>
    /// <param name="status">The link status the read answers.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWithLink(string status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link(status));
        return harness;
    }

    /// <summary>
    /// Cancels the sample link.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The result.</returns>
    private static Task<PaymentCancelResult> CancelAsync(GatewayHarness harness)
    {
        return harness.Gateway.CancelPaymentAsync(AdyenSamples.LinkId, CancellationToken.None);
    }

    /// <summary>
    /// An active link is expired, and the result is cancelled with the link id.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnActiveLink_IsExpired()
    {
        var harness = HarnessWithLink("active");
        harness.Handler.Reply(
            HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("expired"));

        var result = await CancelAsync(harness);

        Assert.Equal(PaymentCancelOutcome.Cancelled, result.Outcome);
        Assert.Equal(AdyenSamples.LinkId, result.GatewayReference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Patch, AdyenSamples.TestLinkPath));
        Assert.Contains("\"status\":\"expired\"", harness.Handler.Requests[1].Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// A link that is already expired is already cancelled and is not patched again.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnExpiredLink_IsAlreadyCancelled()
    {
        var harness = HarnessWithLink("expired");

        var result = await CancelAsync(harness);

        Assert.Equal(PaymentCancelOutcome.AlreadyCancelled, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Patch, AdyenSamples.TestLinkPath));
    }

    /// <summary>
    /// A link that is paid, being paid or in an unknown state cannot be cancelled, and nothing is sent to change it.
    /// </summary>
    /// <param name="status">The link status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("completed")]
    [InlineData("paid")]
    [InlineData("paymentPending")]
    [InlineData("something_new")]
    public async Task CancelPaymentAsync_APaidOrUnclearLink_IsNotCancellable(string status)
    {
        var harness = HarnessWithLink(status);

        var result = await CancelAsync(harness);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Patch, AdyenSamples.TestLinkPath));
    }

    /// <summary>
    /// A link Adyen does not know holds nothing to cancel.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnUnknownLink_IsNotCancellable()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());

        var result = await CancelAsync(harness);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.Null(result.GatewayReference);
    }

    /// <summary>
    /// A link unknown to this environment but known to the other is raised as a mode mismatch.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnUnknownLinkThatTheOtherModeKnows_IsRaised()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith());
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link("active"));

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => CancelAsync(harness));

        Assert.Equal(AdyenFailureKind.OtherModeHasPayment, error.Kind);
    }

    /// <summary>
    /// When Adyen refuses the update because the payer paid in between, the link is read again and the answer is that
    /// it cannot be cancelled.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_APaymentThatSettledMeanwhile_IsNotCancellable()
    {
        var harness = HarnessWithLink("active");
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("completed"));
        harness.Handler.Reply(
            HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error());

        var result = await CancelAsync(harness);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
    }

    /// <summary>
    /// When the update is refused because the link expired in between, it is already cancelled.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_ALinkThatExpiredMeanwhile_IsAlreadyCancelled()
    {
        var harness = HarnessWithLink("active");
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("expired"));
        harness.Handler.Reply(
            HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error());

        var result = await CancelAsync(harness);

        Assert.Equal(PaymentCancelOutcome.AlreadyCancelled, result.Outcome);
    }

    /// <summary>
    /// A refusal of the update while the link is still active is not a settled payment, so it is raised.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_ARefusalWhileTheLinkIsStillActive_IsRaised()
    {
        var harness = HarnessWithLink("active");
        harness.Handler.Reply(
            HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => CancelAsync(harness));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.HttpStatus);
    }

    /// <summary>
    /// Any other failure of the update is raised, since the outcome is not known.
    /// </summary>
    /// <param name="status">The HTTP status of the update.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task CancelPaymentAsync_AnyOtherFailureOfTheUpdate_IsRaised(HttpStatusCode status)
    {
        var harness = HarnessWithLink("active");
        harness.Handler.Reply(HttpMethod.Patch, AdyenSamples.TestLinkPath, status, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => CancelAsync(harness));

        Assert.Equal(status, error.HttpStatus);
    }

    /// <summary>
    /// An update answer that does not say expired is raised, never reported as cancelled.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnAnswerThatIsNotExpired_IsRaised()
    {
        var harness = HarnessWithLink("active");
        harness.Handler.Reply(
            HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("active"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => CancelAsync(harness));

        Assert.Equal(AdyenFailureKind.ExpireNotConfirmed, error.Kind);
    }

    /// <summary>
    /// An answer for another link is never cancelled in the name of the one asked for.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AnAnswerForAnotherLink_IsRefused()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("active", id: "PLOTHER"));

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(() => CancelAsync(harness));

        Assert.Equal(AdyenFailureKind.AnswerForAnotherLink, error.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Patch, AdyenSamples.TestLinkPath));
    }

    /// <summary>
    /// A blank link id is refused before any call.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_ABlankId_IsRefusedBeforeAnyCall()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CancelPaymentAsync(" ", CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
