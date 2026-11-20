using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// What the gateway sends to Adyen because of the payer's e-mail address and the payment link settings.
/// </summary>
public sealed class AdyenLinkOptionsGatewayTests
{
    /// <summary>
    /// Opens a payment and returns the JSON the plugin sent.
    /// </summary>
    /// <param name="instruction">The payment to open; the sample one when <see langword="null"/>.</param>
    /// <param name="settings">The settings that replace the defaults of the harness.</param>
    /// <returns>The sent body, to be disposed by the caller.</returns>
    private static async Task<JsonDocument> OpenAsync(
        PaymentInstruction? instruction = null, Dictionary<string, string?>? settings = null)
    {
        var harness = new GatewayHarness(settings);
        harness.Handler.Reply(HttpMethod.Post, AdyenSamples.TestLinksPath, HttpStatusCode.Created, AdyenSamples.Link("active"));

        await harness.Gateway.CreatePaymentAsync(instruction ?? AdyenSamples.Instruction(), CancellationToken.None);

        return JsonDocument.Parse(Assert.Single(harness.Handler.Requests).Body);
    }

    /// <summary>
    /// With no settings and no e-mail address the body carries none of the optional members, so an installed plugin behaves as before.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithNothingConfigured_SendsNoOptionalMembers()
    {
        using var body = await OpenAsync();

        foreach (var name in new[] { "shopperEmail", "expiresAt", "allowedPaymentMethods", "blockedPaymentMethods" })
        {
            Assert.False(body.RootElement.TryGetProperty(name, out _), name);
        }
    }

    /// <summary>
    /// The payer's address is sent as the shopper e-mail, which decides which methods Adyen offers.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithAPayerEmail_SendsTheShopperEmail()
    {
        using var body = await OpenAsync(AdyenSamples.Instruction() with { PayerEmail = " payer@example.com " });

        Assert.Equal("payer@example.com", body.RootElement.GetProperty("shopperEmail").GetString());
    }

    /// <summary>
    /// An address that cannot be one, or is longer than Adyen takes, is left out instead of making Adyen refuse the link.
    /// </summary>
    /// <param name="address">The address the host sent.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("not an address")]
    [InlineData("no-at-sign")]
    [InlineData("")]
    public async Task CreatePaymentAsync_WithNoUsableAddress_SendsNoShopperEmail(string address)
    {
        using var body = await OpenAsync(AdyenSamples.Instruction() with { PayerEmail = address });

        Assert.False(body.RootElement.TryGetProperty("shopperEmail", out _));
    }

    /// <summary>
    /// The link validity setting becomes the end of that day, as an ISO 8601 moment in UTC.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithLinkExpiryDays_SendsTheEndOfThatDay()
    {
        using var body = await OpenAsync(settings: new() { [AdyenConfigKeys.LinkExpiryDays] = "7" });

        // The harness clock reads 12 November 2026, so seven days ahead ends at the start of the 20th.
        Assert.Equal("2026-11-20T00:00:00Z", body.RootElement.GetProperty("expiresAt").GetString());
    }

    /// <summary>
    /// A validity that is not a whole number of days in range is not sent.
    /// </summary>
    /// <param name="days">The saved text.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("0")]
    [InlineData("70")]
    [InlineData("soon")]
    public async Task CreatePaymentAsync_WithAnUnusableLinkExpiry_SendsNoExpiry(string days)
    {
        using var body = await OpenAsync(settings: new() { [AdyenConfigKeys.LinkExpiryDays] = days });

        Assert.False(body.RootElement.TryGetProperty("expiresAt", out _));
    }

    /// <summary>
    /// The offered and hidden method lists become arrays of types, cleaned.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithMethodLists_SendsThemAsArrays()
    {
        using var body = await OpenAsync(
            settings: new()
            {
                [AdyenConfigKeys.AllowedPaymentMethods] = "scheme, ideal",
                [AdyenConfigKeys.BlockedPaymentMethods] = "paypal",
            });

        var allowed = body.RootElement.GetProperty("allowedPaymentMethods").EnumerateArray().Select(item => item.GetString());
        Assert.Equal(new[] { "scheme", "ideal" }, allowed);
        var blocked = body.RootElement.GetProperty("blockedPaymentMethods").EnumerateArray().Select(item => item.GetString());
        Assert.Equal(new[] { "paypal" }, blocked);
    }
}
