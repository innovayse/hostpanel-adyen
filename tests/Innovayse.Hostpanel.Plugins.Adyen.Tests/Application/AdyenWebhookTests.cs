using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Adyen.Application;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// The webhook: it changes one thing, the recorded payment reference, only for a delivery that passes verification and
/// only for a payment the plugin created, and what it records is bounded.
/// </summary>
public sealed class AdyenWebhookTests
{
    /// <summary>
    /// The warning written when a delivery is refused in test mode.
    /// </summary>
    private const string RefusedWarning =
        "An Adyen webhook was refused: it is unreadable, holds no item or too many, or an item is not of the Test mode "
        + "and merchant account or has no valid signature";

    /// <summary>
    /// The warning written when a second payment reference is named for a payment.
    /// </summary>
    private const string ConflictWarning =
        "An Adyen authorisation named a second payment reference for a payment that already has one, so it was ignored";

    /// <summary>
    /// The store key the sample payment's reference is recorded under.
    /// </summary>
    private static readonly string SampleKey = AdyenPaymentReferences.KeyFor(AdyenSamples.Reference);

    /// <summary>
    /// Reads the text of a raw reply.
    /// </summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The body as text.</returns>
    private static string TextOf(PluginReply reply)
    {
        return Encoding.UTF8.GetString(reply.RawBody.Span);
    }

    /// <summary>
    /// Delivers a body to the gateway as the host would.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <param name="body">The request body.</param>
    /// <returns>The reply.</returns>
    private static Task<PluginReply> DeliverAsync(GatewayHarness harness, string body)
    {
        return harness.Gateway.HandleAsync(AdyenSamples.Delivery(body), CancellationToken.None);
    }

    /// <summary>
    /// Builds a signed authorisation item of a payment of the plugin.
    /// </summary>
    /// <param name="number">The number of the payment.</param>
    /// <returns>The item entry.</returns>
    private static string OwnItem(int number)
    {
        return AdyenSamples.Item(
            GatewayHarness.TestHmacKey,
            "AUTHORISATION",
            "true",
            GatewayHarness.TestMerchantAccount,
            AdyenPaymentReferences.ForOrder("INV-" + number),
            "psp-" + number);
    }

    /// <summary>
    /// A signed successful authorisation is acknowledged with the text Adyen waits for, and its payment reference is
    /// recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ASignedAuthorisationOfAPaymentOfThePlugin_RecordsItsPaymentReference()
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, AdyenSamples.Notification());

        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal("[accepted]", TextOf(reply));
        Assert.Equal(AdyenSamples.PspReference, await harness.Store.ValueOfAsync(SampleKey));
    }

    /// <summary>
    /// A payment the plugin did not create is acknowledged and not recorded, so the other payments of the merchant
    /// account never use up the store.
    /// </summary>
    /// <param name="reference">The merchant reference of the payment.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("INV-2026-0001")]
    [InlineData("hostpanel-")]
    [InlineData("Hostpanel-INV-1")]
    [InlineData("shop-hostpanel-INV-1")]
    public async Task HandleAsync_AnAuthorisationOfAPaymentThePluginDidNotCreate_IsAcknowledgedAndNotRecorded(
        string reference)
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, AdyenSamples.Notification(reference: reference));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal("[accepted]", TextOf(reply));
        Assert.Empty(await harness.Store.KeysAsync());
        Assert.Equal(0, harness.Store.Writes);
    }

    /// <summary>
    /// The same delivery again is acknowledged and writes nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ARedelivery_WritesNothing()
    {
        var harness = new GatewayHarness();

        await DeliverAsync(harness, AdyenSamples.Notification());
        var writes = harness.Store.Writes;
        var again = await DeliverAsync(harness, AdyenSamples.Notification());

        Assert.Equal((int)HttpStatusCode.OK, again.Status);
        Assert.Equal(writes, harness.Store.Writes);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// A second authorisation naming another payment reference for the same merchant reference never replaces the
    /// first, so a refund cannot be redirected, and a warning is written.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ASecondPaymentReferenceForTheSamePayment_KeepsTheFirstAndWarns()
    {
        var harness = new GatewayHarness();

        await DeliverAsync(harness, AdyenSamples.Notification());
        var writes = harness.Store.Writes;
        var second = await DeliverAsync(harness, AdyenSamples.Notification(psp: "8816000000009999"));

        Assert.Equal((int)HttpStatusCode.OK, second.Status);
        Assert.Equal(AdyenSamples.PspReference, await harness.Store.ValueOfAsync(SampleKey));
        Assert.Equal(writes, harness.Store.Writes);
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(ConflictWarning, entry.Message);
    }

    /// <summary>
    /// A delivery signed with the wrong key, with a signature of another item, or with no signature is refused and
    /// writes nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ADeliveryWithoutAValidSignature_IsRefusedAndWritesNothing()
    {
        var harness = new GatewayHarness();
        var otherItem = AdyenSamples.Sign(
            GatewayHarness.TestHmacKey,
            AdyenSamples.PspReference,
            string.Empty,
            GatewayHarness.TestMerchantAccount,
            "hostpanel-INV-OTHER",
            "1050",
            "EUR",
            "AUTHORISATION",
            "true");
        var unsigned = "{\"live\":\"false\",\"notificationItems\":[{\"NotificationRequestItem\":"
            + "{\"eventCode\":\"AUTHORISATION\",\"success\":\"true\","
            + "\"merchantAccountCode\":\"" + GatewayHarness.TestMerchantAccount + "\","
            + "\"merchantReference\":\"" + AdyenSamples.Reference + "\","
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

        Assert.Empty(await harness.Store.KeysAsync());
        Assert.Equal(0, harness.Store.Writes);
        Assert.NotEmpty(harness.Logger.Entries);
        Assert.All(harness.Logger.Entries, entry => Assert.Equal(RefusedWarning, entry.Message));
    }

    /// <summary>
    /// A delivery whose member names are written in another case than the documented one is refused and writes nothing,
    /// even though it is signed with the right key: the names are read exactly, never loosely.
    /// </summary>
    /// <param name="documented">The member name as Adyen documents it.</param>
    /// <param name="written">The same name in another case.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("live", "Live")]
    [InlineData("notificationItems", "NotificationItems")]
    [InlineData("NotificationRequestItem", "notificationRequestItem")]
    [InlineData("hmacSignature", "HmacSignature")]
    [InlineData("pspReference", "PspReference")]
    [InlineData("eventCode", "EventCode")]
    public async Task HandleAsync_ADeliveryWithAMemberNameInAnotherCase_IsRefusedAndWritesNothing(
        string documented, string written)
    {
        var harness = new GatewayHarness();
        var body = AdyenSamples.Notification();
        Assert.Contains($"\"{documented}\":", body, StringComparison.Ordinal);

        var reply = await DeliverAsync(
            harness, body.Replace($"\"{documented}\":", $"\"{written}\":", StringComparison.Ordinal));

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Equal("Invalid notification", TextOf(reply));
        Assert.Empty(await harness.Store.KeysAsync());
        Assert.Equal(0, harness.Store.Writes);
    }

    /// <summary>
    /// A delivery for another merchant account, or one flagged live while the plugin is in test mode, is refused even
    /// when it is signed with the right key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ADeliveryOfAnotherAccountOrMode_IsRefused()
    {
        var harness = new GatewayHarness();

        var otherAccount = await DeliverAsync(harness, AdyenSamples.Notification(account: "SomeoneElse"));
        var otherMode = await DeliverAsync(harness, AdyenSamples.Notification(live: "true"));

        Assert.Equal((int)HttpStatusCode.BadRequest, otherAccount.Status);
        Assert.Equal((int)HttpStatusCode.BadRequest, otherMode.Status);
        Assert.Empty(await harness.Store.KeysAsync());
    }

    /// <summary>
    /// In live mode the live key, account and flag are the ones that count, and a test delivery is refused.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_LiveMode_AcceptsOnlyALiveDelivery()
    {
        var harness = new GatewayHarness(GatewayHarness.LiveWith((AdyenConfigKeys.Mode, "live")));

        var test = await DeliverAsync(harness, AdyenSamples.Notification());
        var live = await DeliverAsync(
            harness,
            AdyenSamples.Notification(
                hmacKey: GatewayHarness.LiveHmacKey, live: "true", account: GatewayHarness.LiveMerchantAccount));

        Assert.Equal((int)HttpStatusCode.BadRequest, test.Status);
        Assert.Equal((int)HttpStatusCode.OK, live.Status);
        Assert.Equal(AdyenSamples.PspReference, await harness.Store.ValueOfAsync(SampleKey));
    }

    /// <summary>
    /// A plugin with no merchant account or no usable HMAC key refuses every delivery, since it can verify none.
    /// </summary>
    /// <param name="setting">The setting that is missing or unusable.</param>
    /// <param name="value">Its value; <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AdyenConfigKeys.TestHmacKey, null)]
    [InlineData(AdyenConfigKeys.TestHmacKey, "not-hex")]
    [InlineData(AdyenConfigKeys.TestHmacKey, "abc")]
    [InlineData(AdyenConfigKeys.TestMerchantAccount, null)]
    public async Task HandleAsync_NoUsableKeyAndAccount_RefusesEveryDelivery(string setting, string? value)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [setting] = value });

        var reply = await DeliverAsync(harness, AdyenSamples.Notification());

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Equal("Webhook is not configured", TextOf(reply));
        Assert.Empty(await harness.Store.KeysAsync());
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(
            "An Adyen webhook arrived but the Test mode has no usable merchant account and HMAC key, so it cannot be "
            + "verified",
            entry.Message);
    }

    /// <summary>
    /// An event that is not a successful authorisation is acknowledged, so Adyen stops sending it, and writes nothing.
    /// </summary>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The success text.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("REFUND", "true")]
    [InlineData("CAPTURE", "true")]
    [InlineData("AUTHORISATION", "false")]
    public async Task HandleAsync_AnEventThatIsNotASuccessfulAuthorisation_IsAcknowledgedAndWritesNothing(
        string eventCode, string success)
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, AdyenSamples.Notification(eventCode: eventCode, success: success));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal("[accepted]", TextOf(reply));
        Assert.Empty(await harness.Store.KeysAsync());
    }

    /// <summary>
    /// A body that cannot be read, or holds no items, is refused.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"live\":\"false\",\"notificationItems\":[]}")]
    public async Task HandleAsync_ABodyItCannotUse_IsRefused(string body)
    {
        var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, body);

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(await harness.Store.KeysAsync());
    }

    /// <summary>
    /// One bad item in a delivery refuses the whole delivery before anything is written, so a good item beside it
    /// records nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_OneItemFailsVerification_WritesNothing()
    {
        var harness = new GatewayHarness();
        var bad = AdyenSamples.Item(
            GatewayHarness.TestHmacKey,
            "AUTHORISATION",
            "true",
            GatewayHarness.TestMerchantAccount,
            "hostpanel-INV-2",
            "8816000000000003",
            "bm90LWEtc2lnbmF0dXJl");

        var reply = await DeliverAsync(harness, AdyenSamples.Envelope("false", OwnItem(1), bad));

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(await harness.Store.KeysAsync());
    }

    /// <summary>
    /// Several good items are all recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_SeveralGoodItems_AreAllRecorded()
    {
        var harness = new GatewayHarness();

        await DeliverAsync(harness, AdyenSamples.Envelope("false", OwnItem(1), OwnItem(2)));

        Assert.Equal("psp-1", await harness.Store.ValueOfAsync(AdyenPaymentReferences.KeyFor("hostpanel-INV-1")));
        Assert.Equal("psp-2", await harness.Store.ValueOfAsync(AdyenPaymentReferences.KeyFor("hostpanel-INV-2")));
    }

    /// <summary>
    /// A delivery of more items than the cap is refused whole, and one of exactly the cap is accepted.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_MoreItemsThanTheCap_IsRefusedAndTheCapItselfIsAccepted()
    {
        var harness = new GatewayHarness();
        var atTheCap = Enumerable.Range(1, AdyenWebhookEndpoint.MaxItems).Select(OwnItem).ToArray();
        var overTheCap = Enumerable.Range(1, AdyenWebhookEndpoint.MaxItems + 1).Select(OwnItem).ToArray();

        var over = await DeliverAsync(harness, AdyenSamples.Envelope("false", overTheCap));
        Assert.Equal((int)HttpStatusCode.BadRequest, over.Status);
        Assert.Empty(await harness.Store.KeysAsync());

        var accepted = await DeliverAsync(harness, AdyenSamples.Envelope("false", atTheCap));
        Assert.Equal((int)HttpStatusCode.OK, accepted.Status);
        Assert.Equal(AdyenWebhookEndpoint.MaxItems + 1, (await harness.Store.KeysAsync()).Count);
    }

    /// <summary>
    /// A body larger than the bound is refused before it is read as JSON, even when what it holds is a valid signed
    /// notification, and one exactly at the bound is accepted.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ABodyOverTheBound_IsRefusedUnreadAndOneAtTheBoundIsAccepted()
    {
        var harness = new GatewayHarness();
        var notification = AdyenSamples.Notification();
        var atTheBound = notification + new string(' ', AdyenWebhookEndpoint.MaxBodyBytes - notification.Length);

        var over = await DeliverAsync(harness, atTheBound + " ");
        Assert.Equal((int)HttpStatusCode.BadRequest, over.Status);
        Assert.Equal("Invalid notification", TextOf(over));
        Assert.Empty(await harness.Store.KeysAsync());

        var accepted = await DeliverAsync(harness, atTheBound);
        Assert.Equal((int)HttpStatusCode.OK, accepted.Status);
        Assert.Equal(AdyenSamples.PspReference, await harness.Store.ValueOfAsync(SampleKey));
    }

    /// <summary>
    /// When the plugin already holds as many payments as it records, the delivery is answered 503 so Adyen sends it
    /// again, a warning is written, and nothing more is stored.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_TheStoreHoldsTheMostItRecords_AnswersServiceUnavailable()
    {
        var harness = new GatewayHarness();
        for (var number = 0; number < AdyenPaymentReferenceStore.MaxRecorded; number++)
        {
            await harness.Store.SetAsync(
                AdyenPaymentReferences.KeyFor("held-" + number), "psp-held", CancellationToken.None);
        }

        var keys = (await harness.Store.KeysAsync()).Count;

        var reply = await DeliverAsync(harness, AdyenSamples.Notification());

        Assert.Equal((int)HttpStatusCode.ServiceUnavailable, reply.Status);
        Assert.Equal("Try again later", TextOf(reply));
        Assert.Equal(keys, (await harness.Store.KeysAsync()).Count);
        var entry = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("An Adyen authorisation could not be recorded because the plugin store is full", entry.Message);
    }

    /// <summary>
    /// When the host refuses the write because its own quota is used up, the refusal is not hidden: the delivery is not
    /// acknowledged, so Adyen sends it again, and nothing is half recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_TheHostRefusesTheWrite_IsNotAcknowledged()
    {
        var harness = new GatewayHarness();
        for (var number = 0; number < PluginStoreLimits.MaxKeys; number++)
        {
            await harness.Store.SetAsync("other:" + number, "x", CancellationToken.None);
        }

        await Assert.ThrowsAsync<PluginStoreQuotaException>(
            () => DeliverAsync(harness, AdyenSamples.Notification()));

        Assert.Null(await harness.Store.ValueOfAsync(SampleKey));
    }

    /// <summary>
    /// A call that is not the declared callback route is answered with a problem and writes nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AnythingButTheDeclaredCallback_IsAnsweredWithAProblem()
    {
        var harness = new GatewayHarness();

        var otherRoute = await harness.Gateway.HandleAsync(
            AdyenSamples.Delivery(AdyenSamples.Notification(), route: "/other"), CancellationToken.None);
        var otherArea = await harness.Gateway.HandleAsync(
            AdyenSamples.Delivery(AdyenSamples.Notification(), area: PluginArea.Client), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Problem, otherRoute.Kind);
        Assert.Equal((int)HttpStatusCode.NotFound, otherRoute.Status);
        Assert.Equal(PluginReplyKind.Problem, otherArea.Kind);
        Assert.Empty(await harness.Store.KeysAsync());
    }

    /// <summary>
    /// The webhook writes no key or signature to the log, whatever the outcome.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ARefusedDelivery_NeverLogsAKeyOrASignature()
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
