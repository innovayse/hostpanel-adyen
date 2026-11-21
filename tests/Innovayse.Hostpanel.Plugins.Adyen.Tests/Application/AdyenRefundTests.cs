using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Application;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// Refunding a paid payment: only against a paid link whose payment reference is known, never twice for one refund id,
/// never beyond what was paid.
/// </summary>
public sealed class AdyenRefundTests
{
    /// <summary>
    /// Builds a harness for a paid link whose payment reference the webhook has recorded, with the refund endpoint
    /// ready.
    /// </summary>
    /// <param name="status">The link status.</param>
    /// <param name="recordReference">Whether the webhook has recorded the payment reference.</param>
    /// <returns>The harness.</returns>
    private static async Task<GatewayHarness> PaidHarnessAsync(string status = "completed", bool recordReference = true)
    {
        var harness = new GatewayHarness();
        if (recordReference)
        {
            await harness.RecordPaymentReferenceAsync();
        }

        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link(status));
        harness.Handler.Reply(
            HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());
        return harness;
    }

    /// <summary>
    /// Builds the instruction of a refund of the sample payment.
    /// </summary>
    /// <param name="amountMinor">The amount to refund.</param>
    /// <param name="refundId">The host's refund id.</param>
    /// <param name="alreadyRefundedMinor">What the host has refunded before.</param>
    /// <returns>The instruction.</returns>
    private static RefundInstruction Refund(
        long amountMinor = 500, string refundId = AdyenSamples.HostRefundId, long alreadyRefundedMinor = 0)
    {
        return new RefundInstruction(AdyenSamples.LinkId, amountMinor, refundId, alreadyRefundedMinor);
    }

    /// <summary>
    /// Counts the refund requests that were posted.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <returns>How many.</returns>
    private static int RefundPosts(GatewayHarness harness)
    {
        return harness.Handler.Count(HttpMethod.Post, AdyenSamples.TestRefundsPath);
    }

    /// <summary>
    /// A refund is made against the recorded payment reference with the amount, the merchant account and the host
    /// refund id.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_APaidPaymentWithARecordedReference_RefundsAgainstThatReference()
    {
        var harness = await PaidHarnessAsync();

        var reference = await harness.Gateway.RefundAsync(Refund(), CancellationToken.None);

        Assert.Equal(AdyenSamples.RefundReference, reference);
        var request = harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(500, body.RootElement.GetProperty("amount").GetProperty("value").GetInt64());
        Assert.Equal("EUR", body.RootElement.GetProperty("amount").GetProperty("currency").GetString());
        Assert.Equal(GatewayHarness.TestMerchantAccount, body.RootElement.GetProperty("merchantAccount").GetString());
        Assert.Equal(AdyenSamples.HostRefundId, body.RootElement.GetProperty("reference").GetString());
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// A transaction id the host kept is the payment reference: the refund is made against it with no payment
    /// reference recorded by the webhook.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ATransactionIdFromTheHost_IsTheReferenceRefundedWithoutTheStore()
    {
        var harness = await PaidHarnessAsync(recordReference: false);

        var reference = await harness.Gateway.RefundAsync(
            Refund() with { TransactionId = AdyenSamples.PspReference }, CancellationToken.None);

        Assert.Equal(AdyenSamples.RefundReference, reference);
        Assert.Equal(1, RefundPosts(harness));
    }

    /// <summary>
    /// A transaction id that is the link id, as plugin versions before this one reported it, or a blank one, is not a
    /// payment reference: the refund falls back to the reference the webhook recorded.
    /// </summary>
    /// <param name="transactionId">The transaction id the host passes.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenSamples.LinkId)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public async Task RefundAsync_ALinkIdOrBlankTransactionId_FallsBackToTheRecordedReference(string? transactionId)
    {
        var harness = await PaidHarnessAsync();

        var reference = await harness.Gateway.RefundAsync(
            Refund() with { TransactionId = transactionId }, CancellationToken.None);

        Assert.Equal(AdyenSamples.RefundReference, reference);
        Assert.Equal(1, RefundPosts(harness));
    }

    /// <summary>
    /// A link id or a blank transaction id with nothing recorded is raised as before, and nothing is sent to refund.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ALinkIdAsTransactionIdAndNothingRecorded_IsRaised()
    {
        var harness = await PaidHarnessAsync(recordReference: false);

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(
            () => harness.Gateway.RefundAsync(
                Refund() with { TransactionId = AdyenSamples.LinkId }, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.PaymentReferenceMissing, error.Kind);
        Assert.Equal(0, RefundPosts(harness));
    }

    /// <summary>
    /// The host refund id is the idempotency key. Against a fake that answers like Adyen does (the first answer for a
    /// key again for a repeat, a new reference for a new key) a retry gets the reference of the first refund, which is
    /// what makes it no second refund, and another refund id gets another reference.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARetryAndAnotherRefund_ShareAndDifferInTheKey()
    {
        var harness = await PaidHarnessAsync();
        harness.Handler.ReplyPerIdempotencyKey(
            HttpMethod.Post,
            AdyenSamples.TestRefundsPath,
            number => AdyenSamples.Refund(refundReference: "880000000000010" + number));

        var first = await harness.Gateway.RefundAsync(Refund(), CancellationToken.None);
        var retry = await harness.Gateway.RefundAsync(Refund(), CancellationToken.None);
        var second = await harness.Gateway.RefundAsync(Refund(refundId: "refund-0002"), CancellationToken.None);

        var keys = harness.Handler.Requests
            .Where(r => r.Method == HttpMethod.Post && r.Path == AdyenSamples.TestRefundsPath)
            .Select(r => r.Headers["Idempotency-Key"])
            .ToArray();
        Assert.Equal("8800000000000101", first);
        Assert.Equal(first, retry);
        Assert.Equal("8800000000000102", second);
        Assert.Equal(AdyenRequestIds.ForRefund(AdyenSamples.HostRefundId), keys[0]);
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[0], keys[2]);
    }

    /// <summary>
    /// The overload without a refund id sends a new key and no reference every time, since it cannot tell a retry from
    /// a second refund.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_NoRefundId_SendsANewKeyEveryTime()
    {
        var harness = await PaidHarnessAsync();

        await harness.Gateway.RefundAsync(AdyenSamples.LinkId, 500, CancellationToken.None);
        await harness.Gateway.RefundAsync(AdyenSamples.LinkId, 500, CancellationToken.None);

        var posts = harness.Handler.Requests.Where(r => r.Path == AdyenSamples.TestRefundsPath).ToArray();
        Assert.NotEqual(posts[0].Headers["Idempotency-Key"], posts[1].Headers["Idempotency-Key"]);
        using var body = JsonDocument.Parse(posts[0].Body);
        Assert.False(body.RootElement.TryGetProperty("reference", out _));
    }

    /// <summary>
    /// A refund id that is blank, an amount that is not above zero and a negative refunded total are refused before any
    /// call.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_BadArguments_AreRefusedBeforeAnyCall()
    {
        var harness = await PaidHarnessAsync();
        var requestsBefore = harness.Handler.Requests.Count;
        var gateway = harness.Gateway;

        await Assert.ThrowsAsync<ArgumentException>(
            () => gateway.RefundAsync(Refund(refundId: " "), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => gateway.RefundAsync(Refund(amountMinor: 0), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => gateway.RefundAsync(Refund(amountMinor: -5), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => gateway.RefundAsync(Refund(alreadyRefundedMinor: -1), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => gateway.RefundAsync(AdyenSamples.LinkId, 0, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => gateway.RefundAsync(new RefundInstruction(" ", 500, "refund-1", 0), CancellationToken.None));

        Assert.Equal(requestsBefore, harness.Handler.Requests.Count);
    }

    /// <summary>
    /// A payment whose reference the webhook has not recorded cannot be refunded yet: it is raised and nothing is sent
    /// to refund.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_NoRecordedPaymentReference_SendsNothing()
    {
        var harness = await PaidHarnessAsync(recordReference: false);

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.PaymentReferenceMissing, error.Kind);
        Assert.Equal(0, RefundPosts(harness));
    }

    /// <summary>
    /// A recent payment whose reference has not arrived is told apart from an old one: it points at the webhook.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARecentPaymentWithNoRecordedReference_PointsAtTheWebhook()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            AdyenSamples.TestLinkPath,
            HttpStatusCode.OK,
            AdyenSamples.Link(updatedAt: "2026-11-12T09:00:00Z"));

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.PaymentReferenceMissing, error.Kind);
        Assert.Contains("webhook", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, RefundPosts(harness));
    }

    /// <summary>
    /// A payment older than the plugin keeps a reference for, whose reference has been removed, is refused with its own
    /// kind and a message that names the age and the Customer Area, not the webhook.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_APaymentWhoseReferenceHasAgedOut_IsRefusedWithItsOwnKindAndMessage()
    {
        var harness = new GatewayHarness();
        await harness.RecordPaymentReferenceAsync();
        harness.Clock.Advance(AdyenPaymentReferenceStore.Retention + TimeSpan.FromDays(1));
        var later = AdyenSamples.Notification(
            reference: AdyenPaymentReferences.ForOrder("INV-LATER"), psp: "8816000000000099");
        await harness.Gateway.HandleAsync(AdyenSamples.Delivery(later), CancellationToken.None);
        harness.Handler.Reply(
            HttpMethod.Get,
            AdyenSamples.TestLinkPath,
            HttpStatusCode.OK,
            AdyenSamples.Link(updatedAt: "2026-11-12T10:00:00Z"));

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.PaymentReferenceExpired, error.Kind);
        Assert.Contains("120 days", error.Message, StringComparison.Ordinal);
        Assert.Contains("Customer Area", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("webhook", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, RefundPosts(harness));
    }

    /// <summary>
    /// A link that is not paid is never refunded.
    /// </summary>
    /// <param name="status">The link status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("active")]
    [InlineData("paymentPending")]
    [InlineData("expired")]
    [InlineData("something_new")]
    public async Task RefundAsync_ALinkThatIsNotPaid_IsRefused(string status)
    {
        var harness = await PaidHarnessAsync(status);

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.LinkNotPaid, error.Kind);
        Assert.Equal(0, RefundPosts(harness));
    }

    /// <summary>
    /// A link Adyen does not know is raised, not read as a state, and nothing is sent to refund.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnUnknownLink_IsRaised()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(HttpStatusCode.NotFound, error.HttpStatus);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>
    /// An answer for another link, or one with no readable amount or no known currency, is never refunded.
    /// </summary>
    /// <param name="id">The link id in the answer.</param>
    /// <param name="amountJson">The JSON text of the amount value.</param>
    /// <param name="currency">The currency in the answer.</param>
    /// <param name="kind">The name of the failure kind expected.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("PLOTHER", "1050", "EUR", nameof(AdyenFailureKind.AnswerForAnotherLink))]
    [InlineData(AdyenSamples.LinkId, "0", "EUR", nameof(AdyenFailureKind.AmountUnreadable))]
    [InlineData(AdyenSamples.LinkId, "1050.5", "EUR", nameof(AdyenFailureKind.AmountUnreadable))]
    [InlineData(AdyenSamples.LinkId, "null", "EUR", nameof(AdyenFailureKind.AmountUnreadable))]
    [InlineData(AdyenSamples.LinkId, "1050", "XXX", nameof(AdyenFailureKind.UnsupportedCurrency))]
    public async Task RefundAsync_AnAnswerThatDoesNotCheckOut_IsRefused(
        string id, string amountJson, string currency, string kind)
    {
        var harness = new GatewayHarness();
        await harness.RecordPaymentReferenceAsync();
        harness.Handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link(
                id: id, amountJson: amountJson, currency: currency));
        harness.Handler.Reply(
            HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(kind, error.Kind.ToString());
        Assert.Equal(0, RefundPosts(harness));
    }

    /// <summary>
    /// A refund beyond what the link was paid, alone or together with what was refunded before, is refused before it is
    /// sent, without any sum that could overflow.
    /// </summary>
    /// <param name="amountMinor">The amount to refund.</param>
    /// <param name="alreadyRefundedMinor">What the host refunded before.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(1051L, 0L)]
    [InlineData(500L, 551L)]
    [InlineData(1L, 1050L)]
    [InlineData(1L, long.MaxValue)]
    [InlineData(1050L, long.MaxValue)]
    public async Task RefundAsync_ARefundBeyondWhatWasPaid_IsRefusedBeforeItIsSent(
        long amountMinor, long alreadyRefundedMinor)
    {
        var harness = await PaidHarnessAsync();

        var error = await Assert.ThrowsAsync<AdyenRefusalException>(
            () => harness.Gateway.RefundAsync(
                Refund(amountMinor, alreadyRefundedMinor: alreadyRefundedMinor), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.RefundExceedsPayment, error.Kind);
        Assert.Equal(0, RefundPosts(harness));
    }

    /// <summary>
    /// A refund that uses up exactly what was paid is made.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARefundThatUsesUpTheRest_IsMade()
    {
        var harness = await PaidHarnessAsync();

        await harness.Gateway.RefundAsync(Refund(500, alreadyRefundedMinor: 550), CancellationToken.None);

        Assert.Equal(1, RefundPosts(harness));
    }

    /// <summary>
    /// An answer that does not say the request was received, names no refund reference, or is for another payment is
    /// raised, with a warning, and never reported as done.
    /// </summary>
    /// <param name="status">The status in the answer.</param>
    /// <param name="paymentReference">The payment reference in the answer.</param>
    /// <param name="refundReference">The refund reference in the answer.</param>
    /// <param name="logged">The status as the warning names it.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("pending", AdyenSamples.PspReference, AdyenSamples.RefundReference, "Unknown")]
    [InlineData("refused", AdyenSamples.PspReference, AdyenSamples.RefundReference, "Unknown")]
    [InlineData("", AdyenSamples.PspReference, AdyenSamples.RefundReference, "Unknown")]
    [InlineData("received", "8816999999999999", AdyenSamples.RefundReference, "Received")]
    [InlineData("received", AdyenSamples.PspReference, "", "Received")]
    public async Task RefundAsync_AnAnswerThatIsNotAReceivedRefund_IsRaisedWithAWarning(
        string status, string paymentReference, string refundReference, string logged)
    {
        var harness = new GatewayHarness();
        await harness.RecordPaymentReferenceAsync();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link());
        harness.Handler.Reply(
            HttpMethod.Post,
            AdyenSamples.TestRefundsPath,
            HttpStatusCode.Created,
            AdyenSamples.Refund(status, paymentReference, refundReference));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.RefundNotAccepted, error.Kind);
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal($"Adyen refund of payment link {AdyenSamples.LinkId} ended with status {logged}", entry.Message);
    }

    /// <summary>
    /// A refusal of the refund is raised with the status and the code and nothing from the body, the key included.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnUnprocessableAnswer_IsRaisedWithoutTheBody()
    {
        var harness = new GatewayHarness();
        await harness.RecordPaymentReferenceAsync();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link());
        harness.Handler.Reply(
            HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error(
                "167"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.HttpStatus);
        Assert.Equal("167", error.ErrorCode);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.NotEmpty(harness.Logger.Entries);
        Assert.All(
            harness.Logger.Entries,
            entry => Assert.DoesNotContain(GatewayHarness.TestApiKey, entry.Message, StringComparison.Ordinal));
    }
}
