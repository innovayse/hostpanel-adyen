using System.Net;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Infrastructure;

/// <summary>The API client: where it calls, how it authenticates, how it reads answers, and what a failure reveals.</summary>
public sealed class AdyenApiClientTests
{
    /// <summary>The euro, the currency of every request in these tests.</summary>
    private static readonly AdyenCurrency Euro = new("EUR", "978");

    /// <summary>The fake Adyen the client talks to.</summary>
    private readonly FakeHttpMessageHandler _handler = new();

    /// <summary>The logger the client writes to.</summary>
    private readonly CapturingLogger<AdyenApiClientTests> _logger = new();

    /// <summary>Builds a client for test mode.</summary>
    /// <returns>The client.</returns>
    private AdyenApiClient TestClient()
    {
        return new AdyenApiClient(
            new HttpClient(_handler),
            new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, GatewayHarness.TestMerchantAccount, null),
            _logger);
    }

    /// <summary>Builds a client for live mode.</summary>
    /// <returns>The client.</returns>
    private AdyenApiClient LiveClient()
    {
        return new AdyenApiClient(
            new HttpClient(_handler),
            new AdyenClientOptions(AdyenMode.Live, GatewayHarness.LiveApiKey, GatewayHarness.LiveMerchantAccount, GatewayHarness.LiveUrlPrefix),
            _logger);
    }

    /// <summary>Creating a link posts to the test host with the key in the key header, an idempotency key and a JSON body with the amount in minor units.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_PostsToTheTestHostWithTheKeyAndAnIdempotencyKey()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        var link = await TestClient().CreatePaymentLinkAsync(AdyenSamples.Instruction(), Euro, CancellationToken.None);

        var request = Assert.Single(_handler.Requests);
        Assert.Equal("checkout-test.adyen.com", request.Host);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
        Assert.Matches("^[0-9a-f]{64}$", request.Headers["Idempotency-Key"]);
        Assert.False(request.Headers.ContainsKey("Authorization"));
        Assert.StartsWith("application/json", request.Headers["Accept"], StringComparison.Ordinal);
        Assert.Equal(AdyenSamples.LinkId, link.Id);
        Assert.Equal(AdyenSamples.PageUrl, link.Url);
        Assert.Equal(1050, link.AmountMinor);

        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(1050, body.RootElement.GetProperty("amount").GetProperty("value").GetInt64());
        Assert.Equal("EUR", body.RootElement.GetProperty("amount").GetProperty("currency").GetString());
        Assert.Equal(GatewayHarness.TestMerchantAccount, body.RootElement.GetProperty("merchantAccount").GetString());
        Assert.Equal(AdyenSamples.Reference, body.RootElement.GetProperty("reference").GetString());
        Assert.Equal(AdyenSamples.ReturnUrl, body.RootElement.GetProperty("returnUrl").GetString());
        Assert.Equal("en-US", body.RootElement.GetProperty("shopperLocale").GetString());
    }

    /// <summary>Live mode calls the live host built from the prefix, on the live path, with the live key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_InLiveModeCallsTheLiveHost()
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        await LiveClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        var request = Assert.Single(_handler.Requests);
        Assert.Equal(AdyenSamples.LiveHost, request.Host);
        Assert.Equal(GatewayHarness.LiveApiKey, request.Headers["X-API-Key"]);
        Assert.False(request.Headers.ContainsKey("Idempotency-Key"));
    }

    /// <summary>The same instruction sends the same idempotency key and a changed one sends another.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_KeysTheCallByTheRequest()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));
        var client = TestClient();

        await client.CreatePaymentLinkAsync(AdyenSamples.Instruction(), Euro, CancellationToken.None);
        await client.CreatePaymentLinkAsync(AdyenSamples.Instruction(), Euro, CancellationToken.None);
        await client.CreatePaymentLinkAsync(AdyenSamples.Instruction(amountMinor: 2000), Euro, CancellationToken.None);

        var keys = _handler.Requests.Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[0], keys[2]);
    }

    /// <summary>The description is cut to what Adyen shows, without splitting a character, and the order number stands in for a blank one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_CutsALongDescriptionWithoutBreakingACharacter()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));
        var client = TestClient();

        await client.CreatePaymentLinkAsync(AdyenSamples.Instruction(description: new string('a', 279) + "\U0001F600tail"), Euro, CancellationToken.None);
        await client.CreatePaymentLinkAsync(AdyenSamples.Instruction(description: "  "), Euro, CancellationToken.None);

        using var cut = JsonDocument.Parse(_handler.Requests[0].Body);
        var description = cut.RootElement.GetProperty("description").GetString();
        Assert.Equal(new string('a', 279), description);
        using var blank = JsonDocument.Parse(_handler.Requests[1].Body);
        Assert.Equal(AdyenSamples.Reference, blank.RootElement.GetProperty("description").GetString());
    }

    /// <summary>A language with no locale sends none.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_SendsNoLocaleForAnUnknownLanguage()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        await TestClient().CreatePaymentLinkAsync(AdyenSamples.Instruction(language: "hy"), Euro, CancellationToken.None);

        using var body = JsonDocument.Parse(_handler.Requests[0].Body);
        Assert.False(body.RootElement.TryGetProperty("shopperLocale", out _));
    }

    /// <summary>Expiring a link patches it with the expired word.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ExpirePaymentLinkAsync_PatchesTheStatusToExpired()
    {
        _handler.Reply(HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("expired"));

        var link = await TestClient().ExpirePaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        using var body = JsonDocument.Parse(_handler.Requests[0].Body);
        Assert.Equal("expired", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("expired", link.Status);
    }

    /// <summary>A refund posts the amount, the merchant account and the host refund id as the reference, under the key it is given, to the escaped payment reference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_PostsTheAmountTheReferenceAndTheKey()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());

        var refund = await TestClient().CreateRefundAsync(AdyenSamples.PspReference, Euro, 500, AdyenSamples.HostRefundId, "key-1", CancellationToken.None);

        var request = Assert.Single(_handler.Requests);
        Assert.Equal("key-1", request.Headers["Idempotency-Key"]);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(500, body.RootElement.GetProperty("amount").GetProperty("value").GetInt64());
        Assert.Equal(GatewayHarness.TestMerchantAccount, body.RootElement.GetProperty("merchantAccount").GetString());
        Assert.Equal(AdyenSamples.HostRefundId, body.RootElement.GetProperty("reference").GetString());
        Assert.Equal(AdyenSamples.RefundReference, refund.Id);
        Assert.Equal(AdyenSamples.PspReference, refund.PaymentId);
        Assert.Equal("received", refund.Status);
    }

    /// <summary>A refund without a host refund id sends no reference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_WithoutAHostRefundId_SendsNoReference()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());

        await TestClient().CreateRefundAsync(AdyenSamples.PspReference, Euro, 500, null, "key-1", CancellationToken.None);

        using var body = JsonDocument.Parse(_handler.Requests[0].Body);
        Assert.False(body.RootElement.TryGetProperty("reference", out _));
    }

    /// <summary>A payment reference that tries to change the path is escaped, so it can never reach another endpoint.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_EscapesThePaymentReference()
    {
        _handler.Reply(HttpMethod.Post, "/v71/payments/a%2Fb%3Fc/refunds", HttpStatusCode.Created, AdyenSamples.Refund());

        await TestClient().CreateRefundAsync("a/b?c", Euro, 500, null, "key-1", CancellationToken.None);

        Assert.Equal("/v71/payments/a%2Fb%3Fc/refunds", _handler.Requests[0].Path);
    }

    /// <summary>A refusal becomes an exception that carries the status and the error code and nothing from the body, the key included.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_ARefusalRevealsOnlyTheStatusAndTheCode()
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error("905"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.HttpStatus);
        Assert.Equal("905", error.ErrorCode);
        Assert.Contains("422", error.Message, StringComparison.Ordinal);
        Assert.Contains("905", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("echo", error.Message, StringComparison.Ordinal);
        Assert.All(_logger.Entries, entry => Assert.DoesNotContain(GatewayHarness.TestApiKey, entry.Message, StringComparison.Ordinal));
    }

    /// <summary>An error page that is not JSON still gives an exception with the status.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnErrorPageThatIsNotJsonStillGivesTheStatus()
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.BadGateway, "<html>bad gateway</html>");

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(HttpStatusCode.BadGateway, error.HttpStatus);
        Assert.Null(error.ErrorCode);
    }

    /// <summary>A success answer that is not the JSON the call promises is a failure with no status, never a guess.</summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    public async Task GetPaymentLinkAsync_AnUnreadableAnswerIsAFailureWithoutAStatus(string body)
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, body);

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Null(error.HttpStatus);
        Assert.DoesNotContain("not json", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A timeout and a broken connection are failures without a status, and the caller's own cancellation stays a cancellation.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_ATimeoutAndABrokenConnectionAreFailuresWithoutAStatus()
    {
        _handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new TaskCanceledException("timed out"));
        var timeout = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));
        Assert.Null(timeout.HttpStatus);

        var broken = new FakeHttpMessageHandler();
        broken.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new HttpRequestException("connection reset"));
        var client = new AdyenApiClient(
            new HttpClient(broken),
            new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, GatewayHarness.TestMerchantAccount, null),
            _logger);
        var reset = await Assert.ThrowsAsync<AdyenApiException>(() => client.GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));
        Assert.Null(reset.HttpStatus);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new TaskCanceledException("cancelled", null, cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, cancelled.Token));
    }
}
