using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// Starting a payment: what is sent, and what is accepted back.
/// </summary>
public sealed class AdyenCreatePaymentTests
{
    /// <summary>
    /// Builds a harness whose fake Adyen answers a created link.
    /// </summary>
    /// <param name="answer">The JSON the create call answers.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessAnswering(string? answer = null)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, answer ?? AdyenSamples.Link("active"));
        return harness;
    }

    /// <summary>
    /// The session carries the link id as the gateway order id and the hosted page as the redirect.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ALinkIsCreated_ReturnsTheLinkIdAndThePage()
    {
        var harness = HarnessAnswering();

        var session = await harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None);

        Assert.Equal(AdyenSamples.LinkId, session.GatewayOrderId);
        Assert.Equal(AdyenSamples.PageUrl, session.RedirectUrl);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// The order number becomes the reference of the link in the format of the plugin, which is how the webhook knows
    /// the payments that are its own.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AnOrderNumber_IsSentAsTheReferenceInThePluginFormat()
    {
        var harness = HarnessAnswering();

        await harness.Gateway.CreatePaymentAsync(
            AdyenSamples.Instruction(orderNumber: "INV-77"), CancellationToken.None);

        Assert.Contains(
            "\"reference\":\"hostpanel-INV-77\"",
            Assert.Single(harness.Handler.Requests).Body,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A return address that is not an absolute https address is refused before any call.
    /// </summary>
    /// <param name="returnUrl">The return address.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("http://billing.example.test/return")]
    [InlineData("/relative/return")]
    [InlineData("")]
    [InlineData("javascript:alert(1)")]
    public async Task CreatePaymentAsync_AReturnAddressThatIsNotHttps_IsRefusedBeforeAnyCall(string returnUrl)
    {
        var harness = HarnessAnswering();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(
                AdyenSamples.Instruction(returnUrl: returnUrl), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// An order number that is blank is refused before any call.
    /// </summary>
    /// <param name="orderNumber">The order number.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreatePaymentAsync_ABlankOrderNumber_IsRefusedBeforeAnyCall(string orderNumber)
    {
        var harness = HarnessAnswering();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(
                AdyenSamples.Instruction(orderNumber: orderNumber), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// An order number too long to become a reference of 80 characters is refused before any call, and the longest is
    /// accepted.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TheLongestOrderNumberAndOneMore_AcceptsOnlyTheFirst()
    {
        var harness = HarnessAnswering();
        var longest = new string('1', AdyenPaymentReferences.MaxOrderNumberLength);

        await harness.Gateway.CreatePaymentAsync(
            AdyenSamples.Instruction(orderNumber: longest), CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(
                AdyenSamples.Instruction(orderNumber: longest + "1"), CancellationToken.None));

        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>
    /// An amount that is not above zero is refused before any call.
    /// </summary>
    /// <param name="amountMinor">The amount.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public async Task CreatePaymentAsync_AnAmountThatIsNotPositive_IsRefusedBeforeAnyCall(long amountMinor)
    {
        var harness = HarnessAnswering();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.CreatePaymentAsync(
                AdyenSamples.Instruction(amountMinor: amountMinor), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// The largest amount a long holds is sent as it is, with nothing scaled or cut.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TheLargestAmount_IsSentWithoutScaling()
    {
        var harness = HarnessAnswering();

        await harness.Gateway.CreatePaymentAsync(
            AdyenSamples.Instruction(amountMinor: long.MaxValue), CancellationToken.None);

        Assert.Contains(
            "\"value\":9223372036854775807", Assert.Single(harness.Handler.Requests).Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// A page that is not Adyen's is never handed to the host.
    /// </summary>
    /// <param name="url">The page address Adyen named.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example/pay")]
    [InlineData("http://test.adyen.link/PL1")]
    [InlineData("https://adyen.link.evil.example/PL1")]
    [InlineData("")]
    public async Task CreatePaymentAsync_APageThatIsNotAdyens_IsNotHandedToTheHost(string url)
    {
        var harness = HarnessAnswering(AdyenSamples.Link("active", url: url));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.LinkNotUsable, error.Kind);
    }

    /// <summary>
    /// A link with no id is never handed to the host, since nothing could be asked about it later.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ALinkWithoutAnId_IsNotHandedToTheHost()
    {
        var harness = HarnessAnswering("{\"status\":\"active\",\"url\":\"" + AdyenSamples.PageUrl + "\"}");

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None));

        Assert.Equal(AdyenFailureKind.LinkNotUsable, error.Kind);
    }

    /// <summary>
    /// A refusal by Adyen is raised, with the status and not the body, so the host does not treat the payment as
    /// started.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AnUnauthorizedAnswer_IsRaisedWithoutTheBody()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Unauthorized, AdyenSamples.Error("000"));

        var error = await Assert.ThrowsAsync<AdyenApiException>(
            () => harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None));

        Assert.Equal(HttpStatusCode.Unauthorized, error.HttpStatus);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, error.Message, StringComparison.Ordinal);
        Assert.NotEmpty(harness.Logger.Entries);
        Assert.All(
            harness.Logger.Entries,
            entry => Assert.DoesNotContain(GatewayHarness.TestApiKey, entry.Message, StringComparison.Ordinal));
    }

    /// <summary>
    /// The same payment asked for twice sends the same idempotency key, so a retry after a timeout cannot make a second
    /// link.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ARetry_SendsTheSameIdempotencyKey()
    {
        var harness = HarnessAnswering();

        await harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None);

        Assert.Equal(
            harness.Handler.Requests[0].Headers["Idempotency-Key"],
            harness.Handler.Requests[1].Headers["Idempotency-Key"]);
    }

    /// <summary>
    /// Against a fake that answers like Adyen does for an idempotency key, an instruction repeated word for word gets
    /// the earlier link back, which is why the host's order number must be unique per attempt, and an instruction with
    /// another order number gets a link of its own.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TheSameInstructionTwice_GetsTheEarlierLinkAndAnotherOrderANewOne()
    {
        var harness = new GatewayHarness();
        harness.Handler.ReplyPerIdempotencyKey(
            HttpMethod.Post,
            AdyenSamples.TestLinksPath,
            number => AdyenSamples.Link(status: "active", id: "PLLINK000" + number));

        var first = await harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None);
        var repeated = await harness.Gateway.CreatePaymentAsync(AdyenSamples.Instruction(), CancellationToken.None);
        var another = await harness.Gateway.CreatePaymentAsync(
            AdyenSamples.Instruction(orderNumber: "INV-2026-0002"), CancellationToken.None);

        Assert.Equal("PLLINK0001", first.GatewayOrderId);
        Assert.Equal(first.GatewayOrderId, repeated.GatewayOrderId);
        Assert.Equal("PLLINK0002", another.GatewayOrderId);
    }
}
