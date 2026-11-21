using System.Globalization;
using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Infrastructure;

/// <summary>
/// The API client: where it calls, how it authenticates, how it reads answers, and what a failure reveals.
/// </summary>
public sealed class AdyenApiClientTests
{
    /// <summary>
    /// The number of bytes the client reads in one step, which is how far past the limit it can have read when it gives
    /// up.
    /// </summary>
    private const int ReadStepBytes = 8192;

    /// <summary>
    /// The euro, the currency of every request in these tests.
    /// </summary>
    private static readonly AdyenCurrency Euro = new("EUR", "978");

    /// <summary>
    /// The fake Adyen the client talks to.
    /// </summary>
    private readonly FakeHttpMessageHandler _handler = new();

    /// <summary>
    /// The logger the client writes to.
    /// </summary>
    private readonly CapturingLogger<AdyenApiClientTests> _logger = new();

    /// <summary>
    /// Posts a create call for the sample instruction.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="instruction">The instruction; the sample one when <see langword="null"/>.</param>
    /// <param name="options">The link options; none when <see langword="null"/>.</param>
    /// <returns>The created link.</returns>
    private static Task<AdyenPaymentLink> CreateAsync(AdyenApiClient client, PaymentInstruction? instruction = null, AdyenLinkOptions? options = null)
    {
        return client.CreatePaymentLinkAsync(
            instruction ?? AdyenSamples.Instruction(), AdyenSamples.Reference, Euro, options ?? AdyenLinkOptions.Default, CancellationToken.None);
    }

    /// <summary>
    /// Builds a client for test mode over a handler.
    /// </summary>
    /// <param name="time">The clock the timeout runs on; the system clock when <see langword="null"/>.</param>
    /// <returns>The client.</returns>
    private AdyenApiClient TestClient(TimeProvider? time = null)
    {
        return new AdyenApiClient(
            new HttpClient(_handler),
            new AdyenClientOptions(AdyenMode.Test, GatewayHarness.TestApiKey, GatewayHarness.TestMerchantAccount, null),
            _logger,
            time ?? TimeProvider.System);
    }

    /// <summary>
    /// Builds a client for live mode.
    /// </summary>
    /// <returns>The client.</returns>
    private AdyenApiClient LiveClient()
    {
        var options = new AdyenClientOptions(
            AdyenMode.Live,
            GatewayHarness.LiveApiKey,
            GatewayHarness.LiveMerchantAccount,
            GatewayHarness.LiveUrlPrefix);
        return new AdyenApiClient(new HttpClient(_handler), options, _logger, TimeProvider.System);
    }

    /// <summary>
    /// Creating a link posts to the test host with the key in the key header and an idempotency key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_InTestMode_PostsToTheTestHostWithTheKeyAndAnIdempotencyKey()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        var link = await CreateAsync(TestClient());

        var request = Assert.Single(_handler.Requests);
        Assert.Equal("checkout-test.adyen.com", request.Host);
        Assert.Equal(GatewayHarness.TestApiKey, request.Headers["X-API-Key"]);
        Assert.Matches("^[0-9a-f]{64}$", request.Headers["Idempotency-Key"]);
        Assert.False(request.Headers.ContainsKey("Authorization"));
        Assert.StartsWith("application/json", request.Headers["Accept"], StringComparison.Ordinal);
        Assert.Equal(AdyenSamples.LinkId, link.Id);
        Assert.Equal(AdyenSamples.PageUrl, link.Url);
        Assert.Equal(1050, link.AmountMinor);
    }

    /// <summary>
    /// The body carries the amount in minor units, the merchant account, the reference, the return address and the
    /// locale.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_TheSampleInstruction_SendsTheDocumentedFields()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        await CreateAsync(TestClient());

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        var root = body.RootElement;
        Assert.Equal(1050, root.GetProperty("amount").GetProperty("value").GetInt64());
        Assert.Equal("EUR", root.GetProperty("amount").GetProperty("currency").GetString());
        Assert.Equal(GatewayHarness.TestMerchantAccount, root.GetProperty("merchantAccount").GetString());
        Assert.Equal(AdyenSamples.Reference, root.GetProperty("reference").GetString());
        Assert.Equal(AdyenSamples.ReturnUrl, root.GetProperty("returnUrl").GetString());
        Assert.Equal("en-US", root.GetProperty("shopperLocale").GetString());
    }

    /// <summary>
    /// The payer's name, country and invoice lines go into the body when the host knows them.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_AKnownPayer_SendsTheNameTheCountryAndTheLines()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));
        var instruction = AdyenSamples.Instruction(amountMinor: 1050) with
        {
            PayerName = "Ada Lovelace",
            BillingCountry = "nl",
            Lines = [new PaymentInvoiceLine("Hosting plan", 1m, 1050)],
        };

        await CreateAsync(TestClient(), instruction);

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        var root = body.RootElement;
        Assert.Equal("Ada", root.GetProperty("shopperName").GetProperty("firstName").GetString());
        Assert.Equal("Lovelace", root.GetProperty("shopperName").GetProperty("lastName").GetString());
        Assert.Equal("NL", root.GetProperty("countryCode").GetString());
        var line = Assert.Single(root.GetProperty("lineItems").EnumerateArray());
        Assert.Equal("Hosting plan", line.GetProperty("description").GetString());
        Assert.Equal(1, line.GetProperty("quantity").GetInt32());
        Assert.Equal(1050, line.GetProperty("amountIncludingTax").GetInt64());
    }

    /// <summary>
    /// A payer the host knows nothing about, or only a one word name and a malformed country, sends none of the three
    /// fields.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_AnUnknownPayer_SendsNoNameNoCountryAndNoLines()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));
        var instruction = AdyenSamples.Instruction() with { PayerName = "Madonna", BillingCountry = "ARM" };

        await CreateAsync(TestClient(), instruction);

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        Assert.False(body.RootElement.TryGetProperty("shopperName", out _));
        Assert.False(body.RootElement.TryGetProperty("countryCode", out _));
        Assert.False(body.RootElement.TryGetProperty("lineItems", out _));
    }

    /// <summary>
    /// Live mode calls the live host built from the prefix, on the live path, with the live key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_InLiveMode_CallsTheLiveHostWithTheLiveKey()
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.LiveLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        await LiveClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        var request = Assert.Single(_handler.Requests);
        Assert.Equal(AdyenSamples.LiveHost, request.Host);
        Assert.Equal(GatewayHarness.LiveApiKey, request.Headers["X-API-Key"]);
        Assert.False(request.Headers.ContainsKey("Idempotency-Key"));
    }

    /// <summary>
    /// The same instruction sends the same idempotency key and a changed one sends another.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_TheSameAndAChangedRequest_ShareAndDifferInTheKey()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));
        var client = TestClient();

        await CreateAsync(client);
        await CreateAsync(client);
        await CreateAsync(client, AdyenSamples.Instruction(amountMinor: 2000));

        var keys = _handler.Requests.Select(r => r.Headers["Idempotency-Key"]).ToArray();
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[0], keys[2]);
    }

    /// <summary>
    /// The description is cut to what Adyen shows, without splitting a character.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_ALongDescription_IsCutWithoutBreakingACharacter()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        await CreateAsync(TestClient(), AdyenSamples.Instruction(description: new string('a', 279) + "\U0001F600tail"));

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        Assert.Equal(new string('a', 279), body.RootElement.GetProperty("description").GetString());
    }

    /// <summary>
    /// A blank description is replaced by the order number the host knows the payment by.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_ABlankDescription_IsTheOrderNumber()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        await CreateAsync(TestClient(), AdyenSamples.Instruction(description: "  "));

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        Assert.Equal(AdyenSamples.OrderNumber, body.RootElement.GetProperty("description").GetString());
    }

    /// <summary>
    /// A language with no locale sends none.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentLinkAsync_ALanguageWithoutALocale_SendsNoLocale()
    {
        _handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        await CreateAsync(TestClient(), AdyenSamples.Instruction(language: "hy"));

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        Assert.False(body.RootElement.TryGetProperty("shopperLocale", out _));
    }

    /// <summary>
    /// Expiring a link patches it with the documented expired word.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ExpirePaymentLinkAsync_ALink_PatchesTheStatusToExpired()
    {
        _handler.Reply(HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("expired"));

        var link = await TestClient().ExpirePaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        Assert.Equal("expired", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("expired", link.Status);
    }

    /// <summary>
    /// A refund posts the amount, the merchant account and the host refund id as the reference, under the key it is
    /// given.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_AHostRefundId_PostsTheAmountTheReferenceAndTheKey()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());

        var refund = await TestClient().CreateRefundAsync(
            AdyenSamples.PspReference, Euro, 500, AdyenSamples.HostRefundId, "key-1", CancellationToken.None);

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

    /// <summary>
    /// The bodies are written exactly as the typed records are declared: the documented names, the amount as a whole
    /// number, and no member for a value that is not there.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Requests_TheExpireAndRefundBodies_AreWrittenExactly()
    {
        _handler.Reply(HttpMethod.Patch, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link("expired"));
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());
        var client = TestClient();

        await client.ExpirePaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);
        await client.CreateRefundAsync(AdyenSamples.PspReference, Euro, 500, null, "key-1", CancellationToken.None);

        Assert.Equal("{\"status\":\"expired\"}", _handler.Requests[0].Body);
        Assert.Equal(
            "{\"amount\":{\"currency\":\"EUR\",\"value\":500},\"merchantAccount\":\""
            + GatewayHarness.TestMerchantAccount + "\"}",
            _handler.Requests[1].Body);
    }

    /// <summary>
    /// A refund without a host refund id sends no reference.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_NoHostRefundId_SendsNoReference()
    {
        _handler.Reply(HttpMethod.Post, AdyenSamples.TestRefundsPath, HttpStatusCode.Created, AdyenSamples.Refund());

        await TestClient(
            ).CreateRefundAsync(AdyenSamples.PspReference, Euro, 500, null, "key-1", CancellationToken.None);

        using var body = JsonDocument.Parse(Assert.Single(_handler.Requests).Body);
        Assert.False(body.RootElement.TryGetProperty("reference", out _));
    }

    /// <summary>
    /// A payment reference that tries to change the path is escaped, so it can never reach another endpoint.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_APaymentReferenceWithPathCharacters_IsEscaped()
    {
        _handler.Reply(
            HttpMethod.Post, "/v71/payments/a%2Fb%3Fc/refunds", HttpStatusCode.Created, AdyenSamples.Refund());

        await TestClient().CreateRefundAsync("a/b?c", Euro, 500, null, "key-1", CancellationToken.None);

        Assert.Equal("/v71/payments/a%2Fb%3Fc/refunds", Assert.Single(_handler.Requests).Path);
    }

    /// <summary>
    /// A refusal becomes an exception that carries the status and the error code and nothing from the body.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_ARefusal_RevealsOnlyTheStatusAndTheCode()
    {
        _handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error("905"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.HttpStatus, error.Kind);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.HttpStatus);
        Assert.Equal("905", error.ErrorCode);
        Assert.Equal("Adyen GetPaymentLink failed: HttpStatus, HTTP 422, error code 905.", error.Message);
        Assert.NotEmpty(_logger.Entries);
        Assert.All(
            _logger.Entries,
            entry => Assert.DoesNotContain(GatewayHarness.TestApiKey, entry.Message, StringComparison.Ordinal));
    }

    /// <summary>
    /// A 422 on the link read is raised as a failure with its status, never read as a state.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnUnprocessableAnswer_IsRaisedWithItsStatus()
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, "{}");

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.HttpStatus);
        Assert.Equal(AdyenFailureKind.HttpStatus, error.Kind);
    }

    /// <summary>
    /// An error page that is not JSON still gives an exception with the status.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnErrorPageThatIsNotJson_StillGivesTheStatus()
    {
        _handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.BadGateway, "<html>bad gateway</html>");

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(HttpStatusCode.BadGateway, error.HttpStatus);
        Assert.Null(error.ErrorCode);
    }

    /// <summary>
    /// A success answer that is not the JSON the call promises is an unreadable answer without a status.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    public async Task GetPaymentLinkAsync_AnUnreadableAnswer_IsAnUnreadableAnswerWithoutAStatus(string body)
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, body);

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.UnreadableAnswer, error.Kind);
        Assert.Null(error.HttpStatus);
        Assert.DoesNotContain("not json", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer larger than the limit is never read whole, and a failure answer larger than it is refused too.
    /// </summary>
    /// <param name="status">The HTTP status of the oversized answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetPaymentLinkAsync_AnAnswerOverTheLimit_IsAnUnreadableAnswer(HttpStatusCode status)
    {
        var body = "{\"padding\":\"" + new string('x', AdyenApiClient.MaxResponseBytes) + "\"}";
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, status, body);

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.UnreadableAnswer, error.Kind);
        Assert.Equal(status, error.HttpStatus);
    }

    /// <summary>
    /// An answer that is exactly as large as the limit is still read.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnAnswerAtTheLimit_IsRead()
    {
        var link = AdyenSamples.Link();
        var filler = new string('x', AdyenApiClient.MaxResponseBytes - link.Length - 13);
        var padded = link[..^1] + ",\"padding\":\"" + filler + "\"}";
        Assert.Equal(AdyenApiClient.MaxResponseBytes, padded.Length);
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, padded);

        var read = await TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Equal(AdyenSamples.LinkId, read.Id);
    }

    /// <summary>
    /// An answer that does not say its length is read in steps and given up on as soon as it passes the limit, so the
    /// plugin never pulls more than the limit and one step off the wire.
    /// </summary>
    /// <param name="status">The HTTP status of the oversized answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetPaymentLinkAsync_AnAnswerOfUnknownLengthOverTheLimit_IsAbandonedAtTheLimit(
        HttpStatusCode status)
    {
        var body = new ChunkedStream(4L * AdyenApiClient.MaxResponseBytes);
        var content = new StreamContent(body);
        Assert.Null(content.Headers.ContentLength);
        _handler.ReplyWithContent(HttpMethod.Get, AdyenSamples.TestLinkPath, status, content);

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.UnreadableAnswer, error.Kind);
        Assert.Equal(status, error.HttpStatus);
        Assert.True(
            body.Produced <= AdyenApiClient.MaxResponseBytes + ReadStepBytes,
            $"The client pulled {body.Produced} bytes off the wire before it gave up.");
    }

    /// <summary>
    /// An answer that announces more than the limit is refused without a byte of its body being read.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnAnswerThatAnnouncesMoreThanTheLimit_IsRefusedUnread()
    {
        var body = new ChunkedStream(AdyenApiClient.MaxResponseBytes + 1L);
        var content = new StreamContent(body);
        content.Headers.ContentLength = AdyenApiClient.MaxResponseBytes + 1L;
        _handler.ReplyWithContent(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, content);

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.UnreadableAnswer, error.Kind);
        Assert.Equal(0, body.Produced);
    }

    /// <summary>
    /// An answer that does not say which address it came from cannot be vouched for and is refused.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnAnswerWithoutItsAddress_IsRefused()
    {
        _handler.ReplyWithoutAddress(HttpMethod.Get, AdyenSamples.TestLinkPath, AdyenSamples.Link());

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.RedirectedAway, error.Kind);
    }

    /// <summary>
    /// An error code that is too long or is not a plain token is dropped: it is in no message, log line or exception
    /// property, and only the status is reported.
    /// </summary>
    /// <param name="code">The code in the error body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("99999999999999999999999999999999999999999999999999")]
    [InlineData("905 injected text")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("905\nforged log line")]
    public async Task GetPaymentLinkAsync_AnErrorCodeThatIsNotAShortToken_IsDropped(string code)
    {
        _handler.Reply(
            HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.UnprocessableEntity, AdyenSamples.Error(code));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Null(error.ErrorCode);
        Assert.Equal("Adyen GetPaymentLink failed: HttpStatus, HTTP 422.", error.Message);
        Assert.NotEmpty(_logger.Entries);
        Assert.All(
            _logger.Entries,
            entry => Assert.DoesNotContain("905", entry.Message, StringComparison.Ordinal));
    }

    /// <summary>
    /// The time of the last status change is read when it is a date, and is missing when it is not.
    /// </summary>
    /// <param name="updatedAt">The member as Adyen wrote it.</param>
    /// <param name="expectedUtc">The expected time in UTC, or <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("2026-07-01T10:15:30+02:00", "2026-07-01T08:15:30Z")]
    [InlineData("yesterday", null)]
    public async Task GetPaymentLinkAsync_TheUpdateTime_IsReadOnlyWhenItIsADate(string updatedAt, string? expectedUtc)
    {
        var link = AdyenSamples.Link(updatedAt: updatedAt);
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, link);

        var read = await TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        DateTimeOffset? expected = expectedUtc is null
            ? null
            : DateTimeOffset.Parse(expectedUtc, CultureInfo.InvariantCulture);

        Assert.Equal(expected, read.UpdatedAt);
    }

    /// <summary>
    /// An answer that says it came from another host, as after a redirect, is never read or believed.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnAnswerFromAnotherHost_IsRefused()
    {
        _handler.ReplyFrom(
            HttpMethod.Get,
            AdyenSamples.TestLinkPath,
            AdyenSamples.Link(),
            new Uri("https://evil.example/v71/paymentLinks/" + AdyenSamples.LinkId));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.RedirectedAway, error.Kind);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer that says it came from the same host over plain http is refused as well.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AnAnswerOverPlainHttp_IsRefused()
    {
        _handler.ReplyFrom(
            HttpMethod.Get,
            AdyenSamples.TestLinkPath,
            AdyenSamples.Link(),
            new Uri("http://checkout-test.adyen.com/v71/paymentLinks/" + AdyenSamples.LinkId));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.RedirectedAway, error.Kind);
    }

    /// <summary>
    /// A timeout is a timeout failure without a status.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_ATimeout_IsATimeoutWithoutAStatus()
    {
        _handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new TaskCanceledException("timed out"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.Timeout, error.Kind);
        Assert.Null(error.HttpStatus);
    }

    /// <summary>
    /// A broken connection is a connection failure without a status.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_ABrokenConnection_IsAConnectionFailureWithoutAStatus()
    {
        _handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new HttpRequestException("connection reset"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.ConnectionFailed, error.Kind);
        Assert.Null(error.HttpStatus);
    }

    /// <summary>
    /// A cancellation the caller asked for stays a cancellation and is not turned into a failure of Adyen.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_TheCallerCancels_StaysACancellation()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, AdyenSamples.Link());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, cancelled.Token));
    }

    /// <summary>
    /// A body that breaks after the headers arrived is a connection failure without a status, and nothing of the
    /// exception that broke it is kept.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_TheBodyBreaksMidStream_IsAConnectionFailureThatKeepsNoCause()
    {
        _handler.ReplyWithContent(
            HttpMethod.Get,
            AdyenSamples.TestLinkPath,
            HttpStatusCode.OK,
            new StreamContent(new FailingReadStream()));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.ConnectionFailed, error.Kind);
        Assert.Null(error.HttpStatus);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain(FailingReadStream.Detail, error.ToString(), StringComparison.Ordinal);
        Assert.All(
            _logger.Entries,
            entry => Assert.DoesNotContain(FailingReadStream.Detail, entry.Message, StringComparison.Ordinal));
    }

    /// <summary>
    /// A call Adyen leaves unanswered for thirty seconds on the client's clock is a timeout, and one second less is
    /// still waiting.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_NoAnswerForThirtySecondsOnTheClock_IsATimeout()
    {
        _handler.Hang(HttpMethod.Get, AdyenSamples.TestLinkPath);
        var time = new FakeTimeProvider();
        var pending = TestClient(time).GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        time.Advance(TimeSpan.FromSeconds(29));
        Assert.False(pending.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));

        var error = await Assert.ThrowsAsync<AdyenApiException>(() => pending);
        Assert.Equal(AdyenFailureKind.Timeout, error.Kind);
        Assert.Null(error.HttpStatus);
        Assert.Null(error.InnerException);
    }

    /// <summary>
    /// A caller that cancels while the call hangs gets a cancellation, not a timeout.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_TheCallerCancelsWhileWaiting_StaysACancellation()
    {
        _handler.Hang(HttpMethod.Get, AdyenSamples.TestLinkPath);
        using var cancel = new CancellationTokenSource();
        var pending = TestClient(new FakeTimeProvider()).GetPaymentLinkAsync(AdyenSamples.LinkId, cancel.Token);

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    /// <summary>
    /// A failure carries no inner exception, whatever failed: the text of a transport failure can repeat what was sent
    /// or received.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_ATransportFailureWithDetail_KeepsNoInnerText()
    {
        const string detail = "SECRET-TRANSPORT-DETAIL";
        _handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new HttpRequestException(detail));
        _handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, new TaskCanceledException(detail));
        var client = TestClient();

        var refused = await Assert.ThrowsAsync<AdyenApiException>(
            () => client.GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));
        var timedOut = await Assert.ThrowsAsync<AdyenApiException>(
            () => client.GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.ConnectionFailed, refused.Kind);
        Assert.Equal(AdyenFailureKind.Timeout, timedOut.Kind);
        Assert.All(
            new[] { refused, timedOut },
            error =>
            {
                Assert.Null(error.InnerException);
                Assert.DoesNotContain(detail, error.ToString(), StringComparison.Ordinal);
            });
    }

    /// <summary>
    /// A transport that breaks with an HTTP failure or with an I/O failure is a connection failure that keeps no cause,
    /// and the one warning it writes names the fault and nothing the cause says.
    /// </summary>
    /// <param name="type">The name of the exception type the transport raises.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(nameof(HttpRequestException))]
    [InlineData(nameof(IOException))]
    public async Task GetPaymentLinkAsync_ATransportFailureOfEitherType_IsAConnectionFailureLoggedByFaultOnly(
        string type)
    {
        const string detail = "SECRET-TRANSPORT-DETAIL";
        Exception failure = type switch
        {
            nameof(HttpRequestException) => new HttpRequestException(detail),
            nameof(IOException) => new IOException(detail),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No such transport failure."),
        };
        _handler.Fail(HttpMethod.Get, AdyenSamples.TestLinkPath, failure);

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.ConnectionFailed, error.Kind);
        Assert.Null(error.HttpStatus);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain(detail, error.ToString(), StringComparison.Ordinal);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("Adyen GetPaymentLink failed: Transport", entry.Message);
    }

    /// <summary>
    /// The client the host gives the plugin does not follow a redirect, so a 3xx answer reaches the plugin as it is and
    /// its credentials are never sent on to the address it names. The shared contract check proves it for the client
    /// the tests build the way the host does.
    /// </summary>
    /// <returns>A task that completes when the check has passed.</returns>
    [Fact]
    public async Task Client_TheHostsHttpClient_DoesNotFollowARedirect()
    {
        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }), CancellationToken.None);
    }

    /// <summary>
    /// A body that is not JSON is an unreadable answer that keeps neither the parser's exception nor the body.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_ABodyThatIsNotJson_KeepsNoInnerText()
    {
        const string detail = "SECRET-BODY-DETAIL";
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, "{\"id\": " + detail + "}");

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(AdyenFailureKind.UnreadableAnswer, error.Kind);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain(detail, error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A member written in another case than the documented one is not read: the names are pinned, not matched
    /// loosely.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentLinkAsync_AMemberInAnotherCase_IsNotRead()
    {
        var link = AdyenSamples.Link().Replace("\"id\"", "\"ID\"", StringComparison.Ordinal);
        Assert.Contains("\"ID\"", link, StringComparison.Ordinal);
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, HttpStatusCode.OK, link);

        var read = await TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None);

        Assert.Null(read.Id);
    }

    /// <summary>
    /// A status that asks the caller to slow down or that Adyen could not serve is told apart from a refusal, with the
    /// status and the code in the message.
    /// </summary>
    /// <param name="status">The HTTP status of the failure.</param>
    /// <param name="kind">The name of the failure kind expected.</param>
    /// <param name="message">The message expected.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(
        HttpStatusCode.TooManyRequests,
        nameof(AdyenFailureKind.RateLimited),
        "Adyen GetPaymentLink failed: RateLimited, HTTP 429, error code 905.")]
    [InlineData(
        HttpStatusCode.InternalServerError,
        nameof(AdyenFailureKind.ServerError),
        "Adyen GetPaymentLink failed: ServerError, HTTP 500, error code 905.")]
    [InlineData(
        HttpStatusCode.ServiceUnavailable,
        nameof(AdyenFailureKind.ServerError),
        "Adyen GetPaymentLink failed: ServerError, HTTP 503, error code 905.")]
    [InlineData(
        HttpStatusCode.NotFound,
        nameof(AdyenFailureKind.HttpStatus),
        "Adyen GetPaymentLink failed: HttpStatus, HTTP 404, error code 905.")]
    public async Task GetPaymentLinkAsync_ARateLimitAndAServerFailure_AreToldApartFromARefusal(
        HttpStatusCode status, string kind, string message)
    {
        _handler.Reply(HttpMethod.Get, AdyenSamples.TestLinkPath, status, AdyenSamples.Error("905"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => TestClient().GetPaymentLinkAsync(AdyenSamples.LinkId, CancellationToken.None));

        Assert.Equal(kind, error.Kind.ToString());
        Assert.Equal(status, error.HttpStatus);
        Assert.Equal(message, error.Message);
    }

    /// <summary>
    /// The new failure kinds take the next values, after the ones already in use.
    /// </summary>
    [Fact]
    public void AdyenFailureKind_TheRateLimitAndTheServerFailure_TakeTheNextValues()
    {
        Assert.Equal(21, (int)AdyenFailureKind.RateLimited);
        Assert.Equal(22, (int)AdyenFailureKind.ServerError);
    }
}
