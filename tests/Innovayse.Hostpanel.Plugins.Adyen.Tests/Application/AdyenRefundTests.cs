using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>Refunding a paid payment: only against a paid link whose payment reference is known, never twice for one refund id, never beyond what was paid.</summary>
public sealed class AdyenRefundTests
{
    /// <summary>Builds a harness for a paid link whose payment reference the webhook has recorded, with the refund endpoint ready.</summary>
    /// <param name="status">The link status.</param>
    /// <param name="amountJson">The JSON text of the link amount value.</param>
    /// <param name="recordReference">Whether the webhook has recorded the payment reference.</param>
    /// <returns>The harness.</returns>
    private static async Task<GatewayHarness> PaidHarnessAsync(string status = "completed", string amountJson = "1050", bool recordReference = true)
    {
        var harness = new GatewayHarness();
        if (recordReference)
        {
            await harness.Store.SetAsync(AdyenPaymentReferences.KeyFor(AdyenSamples.Reference), AdyenSamples.PspReference, CancellationToken.None);
        }

        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link(status, amountJson: amountJson));
        harness.Handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());
        return harness;
    }

    /// <summary>Builds the instruction of a refund of the sample payment.</summary>
    /// <param name="amountMinor">The amount to refund.</param>
    /// <param name="refundId">The host's refund id.</param>
    /// <param name="alreadyRefundedMinor">What the host has refunded before.</param>
    /// <returns>The instruction.</returns>
    private static RefundInstruction Refund(long amountMinor = 500, string refundId = AdyenSamples.HostRefundId, long alreadyRefundedMinor = 0)
    {
        return new RefundInstruction(AdyenSamples.LinkId, amountMinor, refundId, alreadyRefundedMinor);
    }

    /// <summary>A refund of a paid payment is made against the recorded payment reference with the amount, the merchant account and the host refund id, and answers Adyen's refund reference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefundsAgainstTheRecordedPaymentReference()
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

    /// <summary>The host refund id is the idempotency key: a retry sends the same key and gets the same reference, another refund id sends another key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_KeysTheCallByTheHostRefundId()
    {
        var harness = await PaidHarnessAsync();

        var first = await harness.Gateway.RefundAsync(Refund(), CancellationToken.None);
        var retry = await harness.Gateway.RefundAsync(Refund(), CancellationToken.None);
        await harness.Gateway.RefundAsync(Refund(refundId: "refund-0002"), CancellationToken.None);

        var keys = harness.Handler.Requests.Where(r => r.Method == HttpMethod.Post).Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.Equal(first, retry);
        Assert.Equal(AdyenRequestIds.ForRefund(AdyenSamples.HostRefundId), keys[0]);
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[0], keys[2]);
    }

    /// <summary>The overload without a refund id sends a new key and no reference every time, since it cannot tell a retry from a second refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithoutARefundId_SendsANewKeyEveryTime()
    {
        var harness = await PaidHarnessAsync();

        await harness.Gateway.RefundAsync(AdyenSamples.LinkId, 500, CancellationToken.None);
        await harness.Gateway.RefundAsync(AdyenSamples.LinkId, 500, CancellationToken.None);

        var posts = harness.Handler.Requests.Where(r => r.Method == HttpMethod.Post).ToArray();
        Assert.NotEqual(posts[0].Headers["Idempotency-Key"], posts[1].Headers["Idempotency-Key"]);
        using var body = JsonDocument.Parse(posts[0].Body);
        Assert.False(body.RootElement.TryGetProperty("reference", out _));
    }

    /// <summary>A refund id that is blank, an amount that is not above zero and a negative already refunded total are refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesBadArgumentsBeforeAnyCall()
    {
        var harness = await PaidHarnessAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.RefundAsync(Refund(refundId: " "), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => harness.Gateway.RefundAsync(Refund(amountMinor: 0), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => harness.Gateway.RefundAsync(Refund(amountMinor: -5), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => harness.Gateway.RefundAsync(Refund(alreadyRefundedMinor: -1), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => harness.Gateway.RefundAsync(AdyenSamples.LinkId, 0, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.RefundAsync(new RefundInstruction(" ", 500, "refund-1", 0), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A payment whose reference the webhook has not recorded cannot be refunded yet: it is raised and nothing is sent to refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithoutARecordedPaymentReference_SendsNothing()
    {
        var harness = await PaidHarnessAsync(recordReference: false);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Contains("webhook", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, AdyenSamples.TestRefundsPath));
    }

    /// <summary>A link that is not paid is never refunded.</summary>
    /// <param name="status">The link status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("active")]
    [InlineData("paymentPending")]
    [InlineData("expired")]
    [InlineData("something_new")]
    public async Task RefundAsync_RefusesALinkThatIsNotPaid(string status)
    {
        var harness = await PaidHarnessAsync(status);

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, AdyenSamples.TestRefundsPath));
    }

    /// <summary>A link Adyen does not know is raised, not read as a state, and nothing is sent to refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RaisesAnUnknownLink()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.NotFound, AdyenSamples.Error());

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(HttpStatusCode.NotFound, error.HttpStatus);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>An answer for another link, or one with no readable amount or no known currency, is never refunded.</summary>
    /// <param name="id">The link id in the answer.</param>
    /// <param name="amountJson">The JSON text of the amount value.</param>
    /// <param name="currency">The currency in the answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("PLOTHER", "1050", "EUR")]
    [InlineData(AdyenSamples.LinkId, "0", "EUR")]
    [InlineData(AdyenSamples.LinkId, "1050.5", "EUR")]
    [InlineData(AdyenSamples.LinkId, "null", "EUR")]
    [InlineData(AdyenSamples.LinkId, "1050", "XXX")]
    public async Task RefundAsync_RefusesAnAnswerThatDoesNotCheckOut(string id, string amountJson, string currency)
    {
        var harness = new GatewayHarness();
        await harness.Store.SetAsync(AdyenPaymentReferences.KeyFor(AdyenSamples.Reference), AdyenSamples.PspReference, CancellationToken.None);
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link(id: id, amountJson: amountJson, currency: currency));
        harness.Handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, AdyenSamples.TestRefundsPath));
    }

    /// <summary>A refund beyond what the link was paid, alone or together with what was refunded before, is refused before it is sent, without any sum that could overflow.</summary>
    /// <param name="amountMinor">The amount to refund.</param>
    /// <param name="alreadyRefundedMinor">What the host refunded before.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(1051L, 0L)]
    [InlineData(500L, 551L)]
    [InlineData(1L, 1050L)]
    [InlineData(1L, long.MaxValue)]
    [InlineData(1050L, long.MaxValue)]
    public async Task RefundAsync_RefusesARefundBeyondWhatWasPaid(long amountMinor, long alreadyRefundedMinor)
    {
        var harness = await PaidHarnessAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(Refund(amountMinor, alreadyRefundedMinor: alreadyRefundedMinor), CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, AdyenSamples.TestRefundsPath));
    }

    /// <summary>A refund that uses up exactly what was paid is made.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AllowsARefundThatUsesUpTheRest()
    {
        var harness = await PaidHarnessAsync();

        await harness.Gateway.RefundAsync(Refund(500, alreadyRefundedMinor: 550), CancellationToken.None);

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, AdyenSamples.TestRefundsPath));
    }

    /// <summary>An answer that does not say the request was received, names no refund reference, or is for another payment is raised, with a warning, and never reported as done.</summary>
    /// <param name="status">The status in the answer.</param>
    /// <param name="paymentReference">The payment reference in the answer.</param>
    /// <param name="refundReference">The refund reference in the answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("pending", AdyenSamples.PspReference, AdyenSamples.RefundReference)]
    [InlineData("refused", AdyenSamples.PspReference, AdyenSamples.RefundReference)]
    [InlineData("", AdyenSamples.PspReference, AdyenSamples.RefundReference)]
    [InlineData("received", "8816999999999999", AdyenSamples.RefundReference)]
    [InlineData("received", AdyenSamples.PspReference, "")]
    public async Task RefundAsync_RaisesAnAnswerThatIsNotAReceivedRefund(string status, string paymentReference, string refundReference)
    {
        var harness = new GatewayHarness();
        await harness.Store.SetAsync(AdyenPaymentReferences.KeyFor(AdyenSamples.Reference), AdyenSamples.PspReference, CancellationToken.None);
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link());
        harness.Handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund(status, paymentReference, refundReference));

        await Assert.ThrowsAsync<AdyenApiException>(() => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(LogLevel.Warning, Assert.Single(harness.Logger.Entries).Level);
    }

    /// <summary>A refusal of the refund is raised with the status and the code and nothing from the body, the key included.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RaisesARefusalWithoutTheBody()
    {
        var harness = new GatewayHarness();
        await harness.Store.SetAsync(AdyenPaymentReferences.KeyFor(AdyenSamples.Reference), AdyenSamples.PspReference, CancellationToken.None);
        harness.Handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link());
        harness.Handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error("167"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => harness.Gateway.RefundAsync(Refund(), CancellationToken.None));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.HttpStatus);
        Assert.Equal("167", error.ErrorCode);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.All(harness.Logger.Entries, entry => Assert.DoesNotContain(GatewayHarness.TestApiKey, entry.Message, StringComparison.Ordinal));
    }
}
