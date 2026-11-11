using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>The webhook: it changes one thing, the recorded payment reference, and only for a delivery that passes verification.</summary>
public sealed class AdyenWebhookTests
{
    /// <summary>The store key the sample payment's reference is recorded under.</summary>
    private static readonly string SampleKey = AdyenPaymentReferences.KeyFor(AdyenSamples.Reference);

    /// <summary>Reads the text of a raw reply.</summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The body as text.</returns>
    private static string TextOf(PluginReply reply)
    {
        return Encoding.UTF8.GetString(reply.RawBody.Span);
    }

    /// <summary>Delivers a body to the gateway as the host would.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="body">The request body.</param>
    /// <returns>The reply.</returns>
    private static Task<PluginReply> DeliverAsync(GatewayHarness harness, string body)
    {
        return harness.Gateway.HandleAsync(AdyenSamples.Delivery(body), CancellationToken.None);
    }

    /// <summary>A correctly signed successful authorisation is acknowledged with the text Adyen waits for, and its payment reference is recorded under the merchant reference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RecordsThePaymentReferenceOfASignedAuthorisation()
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, AdyenSamples.Notification());

        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal("[accepted]", TextOf(reply));
        Assert.Equal(AdyenSamples.PspReference, harness.Store.Values[SampleKey]);
        Assert.Single(harness.Store.Values);
    }

    /// <summary>The same delivery again is acknowledged and writes nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ARedeliveryWritesNothing()
    {
        var harness = new GatewayHarness();

        await DeliverAsync(harness, AdyenSamples.Notification());
        var again = await DeliverAsync(harness, AdyenSamples.Notification());

        Assert.Equal((int)HttpStatusCode.OK, again.Status);
        Assert.Equal(1, harness.Store.Writes);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>A second authorisation naming another payment reference for the same merchant reference never replaces the first, so a refund cannot be redirected, and a warning is written.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_KeepsTheFirstPaymentReference()
    {
        var harness = new GatewayHarness();

        await DeliverAsync(harness, AdyenSamples.Notification());
        var second = await DeliverAsync(harness, AdyenSamples.Notification(psp: "8816000000009999"));

        Assert.Equal((int)HttpStatusCode.OK, second.Status);
        Assert.Equal(AdyenSamples.PspReference, harness.Store.Values[SampleKey]);
        Assert.Equal(1, harness.Store.Writes);
        Assert.Equal(LogLevel.Warning, Assert.Single(harness.Logger.Entries).Level);
    }

    /// <summary>A delivery signed with the wrong key, with a signature of another item, or with no signature is refused and writes nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusesADeliveryWithoutAValidSignature()
    {
        var harness = new GatewayHarness();
        var otherItem = AdyenSamples.Sign(
            GatewayHarness.TestHmacKey,
            AdyenSamples.PspReference,
            string.Empty,
            GatewayHarness.TestMerchantAccount,
            "INV-OTHER",
            "1050",
            "EUR",
            "AUTHORISATION",
            "true");
        var unsigned = "{\"live\":\"false\",\"notificationItems\":[{\"NotificationRequestItem\":{\"eventCode\":\"AUTHORISATION\",\"success\":\"true\","
            + "\"merchantAccountCode\":\"" + GatewayHarness.TestMerchantAccount + "\",\"merchantReference\":\"" + AdyenSamples.Reference + "\","
            + "\"pspReference\":\"" + AdyenSamples.PspReference + "\"}}]}";

        foreach (var body in new[]
        {
            AdyenSamples.Notification(hmacKey: GatewayHarness.LiveHmacKey),
            AdyenSamples.Notification(signature: otherItem),
            AdyenSamples.Notification(signature: "bm90LWEtc2lnbmF0dXJl"),
            unsigned,
        })
        {
            var reply = await DeliverAsync(harness, body);

            Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
            Assert.Equal("Invalid notification", TextOf(reply));
        }

        Assert.Empty(harness.Store.Values);
        Assert.Equal(0, harness.Store.Writes);
    }

    /// <summary>A delivery for another merchant account, or one flagged live while the plugin is in test mode, is refused even when it is signed with the right key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusesADeliveryOfAnotherAccountOrMode()
    {
        var harness = new GatewayHarness();

        var otherAccount = await DeliverAsync(harness, AdyenSamples.Notification(account: "SomeoneElse"));
        var otherMode = await DeliverAsync(harness, AdyenSamples.Notification(live: "true"));

        Assert.Equal((int)HttpStatusCode.BadRequest, otherAccount.Status);
        Assert.Equal((int)HttpStatusCode.BadRequest, otherMode.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>In live mode the live key, account and flag are the ones that count, and a test delivery is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_InLiveModeAcceptsOnlyALiveDelivery()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "live")));

        var test = await DeliverAsync(harness, AdyenSamples.Notification());
        var live = await DeliverAsync(
            harness,
            AdyenSamples.Notification(hmacKey: GatewayHarness.LiveHmacKey, live: "true", account: GatewayHarness.LiveMerchantAccount));

        Assert.Equal((int)HttpStatusCode.BadRequest, test.Status);
        Assert.Equal((int)HttpStatusCode.OK, live.Status);
        Assert.Equal(AdyenSamples.PspReference, harness.Store.Values[SampleKey]);
    }

    /// <summary>A plugin with no merchant account or no usable HMAC key refuses every delivery, since it can verify none.</summary>
    /// <param name="setting">The setting that is missing or unusable.</param>
    /// <param name="value">Its value; <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenConfigKeys.TestHmacKey, null)]
    [InlineData(AdyenConfigKeys.TestHmacKey, "not-hex")]
    [InlineData(AdyenConfigKeys.TestHmacKey, "abc")]
    [InlineData(AdyenConfigKeys.TestMerchantAccount, null)]
    public async Task HandleAsync_RefusesEveryDeliveryWithoutAUsableKeyAndAccount(string setting, string? value)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [setting] = value });

        var reply = await DeliverAsync(harness, AdyenSamples.Notification());

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Equal("Webhook is not configured", TextOf(reply));
        Assert.Empty(harness.Store.Values);
        Assert.DoesNotContain(harness.Logger.Entries, entry => entry.Message.Contains(GatewayHarness.TestHmacKey, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>An event that is not a successful authorisation is acknowledged, so Adyen stops sending it, and writes nothing.</summary>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The success text.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("REFUND", "true")]
    [InlineData("CAPTURE", "true")]
    [InlineData("AUTHORISATION", "false")]
    public async Task HandleAsync_AcknowledgesAnEventItDoesNotActOn(string eventCode, string success)
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, AdyenSamples.Notification(eventCode: eventCode, success: success));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal("[accepted]", TextOf(reply));
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A body that cannot be read, or holds no items, is refused.</summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"live\":\"false\",\"notificationItems\":[]}")]
    public async Task HandleAsync_RefusesABodyItCannotUse(string body)
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, body);

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>One bad item in a delivery refuses the whole delivery before anything is written, so a good item beside it records nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_WritesNothingWhenAnyItemFailsVerification()
    {
        var harness = new GatewayHarness();
        var good = AdyenSamples.Item(GatewayHarness.TestHmacKey, "AUTHORISATION", "true", GatewayHarness.TestMerchantAccount, AdyenSamples.Reference, AdyenSamples.PspReference);
        var bad = AdyenSamples.Item(GatewayHarness.TestHmacKey, "AUTHORISATION", "true", GatewayHarness.TestMerchantAccount, "INV-2", "8816000000000003", "bm90LWEtc2lnbmF0dXJl");

        var reply = await DeliverAsync(harness, AdyenSamples.Envelope("false", good, bad));

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>Several good items are all recorded.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RecordsEverySuccessfulAuthorisationOfADelivery()
    {
        var harness = new GatewayHarness();
        var first = AdyenSamples.Item(GatewayHarness.TestHmacKey, "AUTHORISATION", "true", GatewayHarness.TestMerchantAccount, "INV-1", "psp-1");
        var second = AdyenSamples.Item(GatewayHarness.TestHmacKey, "AUTHORISATION", "true", GatewayHarness.TestMerchantAccount, "INV-2", "psp-2");

        await DeliverAsync(harness, AdyenSamples.Envelope("false", first, second));

        Assert.Equal("psp-1", harness.Store.Values[AdyenPaymentReferences.KeyFor("INV-1")]);
        Assert.Equal("psp-2", harness.Store.Values[AdyenPaymentReferences.KeyFor("INV-2")]);
    }

    /// <summary>A call that is not the declared callback route is answered with a problem and writes nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AnswersAProblemForAnythingButTheDeclaredCallback()
    {
        var harness = new GatewayHarness();

        var otherRoute = await harness.Gateway.HandleAsync(AdyenSamples.Delivery(AdyenSamples.Notification(), route: "/other"), CancellationToken.None);
        var otherArea = await harness.Gateway.HandleAsync(AdyenSamples.Delivery(AdyenSamples.Notification(), area: PluginArea.Client), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Problem, otherRoute.Kind);
        Assert.Equal((int)HttpStatusCode.NotFound, otherRoute.Status);
        Assert.Equal(PluginReplyKind.Problem, otherArea.Kind);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>The webhook writes no key or signature to the log, whatever the outcome.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_NeverLogsAKeyOrASignature()
    {
        var harness = new GatewayHarness();
        var body = AdyenSamples.Notification(signature: "c2VjcmV0LXNpZ25hdHVyZQ==");

        await DeliverAsync(harness, body);

        Assert.NotEmpty(harness.Logger.Entries);
        Assert.All(
            harness.Logger.Entries,
            entry =>
            {
                Assert.DoesNotContain(GatewayHarness.TestHmacKey, entry.Message, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("c2VjcmV0LXNpZ25hdHVyZQ==", entry.Message, StringComparison.Ordinal);
            });
    }
}
