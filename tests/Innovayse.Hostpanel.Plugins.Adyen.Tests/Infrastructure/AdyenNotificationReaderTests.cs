using System.Text;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Infrastructure;

/// <summary>
/// Reading the body of a webhook delivery.
/// </summary>
public sealed class AdyenNotificationReaderTests
{
    /// <summary>
    /// Reads a body text.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <returns>The items, or <see langword="null"/> when the body cannot be read.</returns>
    private static IReadOnlyList<AdyenNotification>? Read(string body)
    {
        return new AdyenNotificationReader().Read(Encoding.UTF8.GetBytes(body));
    }

    /// <summary>
    /// A standard delivery is read field by field, with the amount as the integer text and the flags as booleans.
    /// </summary>
    [Fact]
    public void Read_AStandardDelivery_IsReadFieldByField()
    {
        var items = Read(AdyenSamples.Notification(live: "true"));

        var item = Assert.Single(items!);
        Assert.True(item.Live);
        Assert.True(item.Success);
        Assert.Equal(AdyenSamples.PspReference, item.PspReference);
        Assert.Equal(AdyenSamples.Reference, item.MerchantReference);
        Assert.Equal(GatewayHarness.TestMerchantAccount, item.MerchantAccountCode);
        Assert.Equal("1050", item.AmountValue);
        Assert.Equal("EUR", item.AmountCurrency);
        Assert.Equal("AUTHORISATION", item.EventCode);
        Assert.NotNull(item.Signature);
    }

    /// <summary>
    /// The flags are read when they are JSON booleans too.
    /// </summary>
    [Fact]
    public void Read_BooleanFlags_AreRead()
    {
        var items = Read(
            "{\"live\":false,\"notificationItems\":[{\"NotificationRequestItem\":"
            + "{\"success\":true,\"eventCode\":\"AUTHORISATION\"}}]}");

        var item = Assert.Single(items!);
        Assert.False(item.Live);
        Assert.True(item.Success);
    }

    /// <summary>
    /// A flag that is missing or is not true or false reads as unknown.
    /// </summary>
    [Fact]
    public void Read_AnUnclearFlag_IsUnknown()
    {
        var items = Read("{\"live\":\"maybe\",\"notificationItems\":[{\"NotificationRequestItem\":{\"success\":5}}]}");

        var item = Assert.Single(items!);
        Assert.Null(item.Live);
        Assert.Null(item.Success);
    }

    /// <summary>
    /// Several items are read in order.
    /// </summary>
    [Fact]
    public void Read_SeveralItems_KeepTheirOrder()
    {
        var first = AdyenSamples.Item(
            GatewayHarness.TestHmacKey,
            "AUTHORISATION",
            "true",
            GatewayHarness.TestMerchantAccount,
            "ORDER-1",
            "psp-1");
        var second = AdyenSamples.Item(
            GatewayHarness.TestHmacKey, "REFUND", "true", GatewayHarness.TestMerchantAccount, "ORDER-2", "psp-2");

        var items = Read(AdyenSamples.Envelope("false", first, second));

        Assert.Equal(new[] { "ORDER-1", "ORDER-2" }, items!.Select(i => i.MerchantReference).ToArray());
    }

    /// <summary>
    /// A name of the envelope or of an entry written in another case than the documented one is not read: the list or
    /// the item it names is missing, so the body cannot be used.
    /// </summary>
    /// <param name="documented">The member name as Adyen documents it.</param>
    /// <param name="written">The same name in another case.</param>
    [Theory]
    [InlineData("notificationItems", "NotificationItems")]
    [InlineData("notificationItems", "NOTIFICATIONITEMS")]
    [InlineData("NotificationRequestItem", "notificationRequestItem")]
    [InlineData("NotificationRequestItem", "NOTIFICATIONREQUESTITEM")]
    public void Read_AnEnvelopeOrEntryNameInAnotherCase_GivesNothing(string documented, string written)
    {
        var body = AdyenSamples.Notification();
        Assert.Contains($"\"{documented}\":", body, StringComparison.Ordinal);

        Assert.NotNull(Read(body));
        Assert.Null(Read(body.Replace($"\"{documented}\":", $"\"{written}\":", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A member of the envelope or of an item written in another case than the documented one is not read: it reads as
    /// missing, while the members written as documented are still read.
    /// </summary>
    [Fact]
    public void Read_AnItemMemberInAnotherCase_ReadsAsMissing()
    {
        var items = Read(
            "{\"Live\":\"true\",\"notificationItems\":[{\"NotificationRequestItem\":"
            + "{\"EventCode\":\"AUTHORISATION\",\"Success\":\"true\",\"PspReference\":\"psp-1\","
            + "\"merchantReference\":\"ORDER-1\",\"additionalData\":{\"HmacSignature\":\"c2ln\"},"
            + "\"amount\":{\"Value\":1050,\"currency\":\"EUR\"}}}]}");

        var item = Assert.Single(items!);
        Assert.Null(item.Live);
        Assert.Null(item.EventCode);
        Assert.Null(item.Success);
        Assert.Null(item.PspReference);
        Assert.Null(item.Signature);
        Assert.Null(item.AmountValue);
        Assert.Equal("ORDER-1", item.MerchantReference);
        Assert.Equal("EUR", item.AmountCurrency);
    }

    /// <summary>
    /// A body that is not JSON, is not an object, has no item list or holds an entry without an item cannot be read.
    /// </summary>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"notificationItems\":[null]}")]
    [InlineData("{\"notificationItems\":[{}]}")]
    [InlineData("{\"notificationItems\":\"x\"}")]
    public void Read_ABodyItCannotUse_GivesNothing(string body)
    {
        Assert.Null(Read(body));
    }
}
