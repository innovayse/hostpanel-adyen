using System.Security.Cryptography;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// Synthetic Adyen answers, requests and webhook deliveries. Nothing here is a real merchant, key or payer.
/// </summary>
internal static class AdyenSamples
{
    /// <summary>
    /// The payment link id every sample uses.
    /// </summary>
    public const string LinkId = "PL1A2B3C4D5E6F7A8B";

    /// <summary>
    /// The order number of the sample payment, as the host names it.
    /// </summary>
    public const string OrderNumber = "INV-2026-0001";

    /// <summary>
    /// The merchant reference of the sample link: the order number in the format the plugin makes.
    /// </summary>
    public const string Reference = AdyenPaymentReferences.Prefix + OrderNumber;

    /// <summary>
    /// The payment reference Adyen reports for the sample payment.
    /// </summary>
    public const string PspReference = "8816000000000001";

    /// <summary>
    /// The reference of the sample refund request.
    /// </summary>
    public const string RefundReference = "8816000000000002";

    /// <summary>
    /// The refund id the host would store for the sample refund.
    /// </summary>
    public const string HostRefundId = "refund-0001";

    /// <summary>
    /// The address of the payment page of the sample link.
    /// </summary>
    public const string PageUrl = "https://test.adyen.link/PL1A2B3C4D5E6F7A8B";

    /// <summary>
    /// The return address of the sample payment.
    /// </summary>
    public const string ReturnUrl = "https://billing.example.test/invoices/1/return";

    /// <summary>
    /// The path of the sample link on the test environment.
    /// </summary>
    public const string TestLinkPath = "/v71/paymentLinks/" + LinkId;

    /// <summary>
    /// The path of the payment links collection on the test environment.
    /// </summary>
    public const string TestLinksPath = "/v71/paymentLinks";

    /// <summary>
    /// The path of the refunds of the sample payment on the test environment.
    /// </summary>
    public const string TestRefundsPath = "/v71/payments/" + PspReference + "/refunds";

    /// <summary>
    /// The path of the sample link on the live environment.
    /// </summary>
    public const string LiveLinkPath = "/checkout/v71/paymentLinks/" + LinkId;

    /// <summary>
    /// The host of the live environment for the sample live prefix.
    /// </summary>
    public const string LiveHost = GatewayHarness.LiveUrlPrefix + "-checkout-live.adyenpayments.com";

    /// <summary>
    /// The moment every test clock starts at, which the samples that carry a time are written around.
    /// </summary>
    public static readonly DateTimeOffset ClockStart = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Builds a payment instruction for the sample order.
    /// </summary>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="orderNumber">The order number.</param>
    /// <param name="description">The description, or <see langword="null"/>.</param>
    /// <param name="language">The page language, or <see langword="null"/>.</param>
    /// <param name="returnUrl">The return address.</param>
    /// <returns>The instruction.</returns>
    public static PaymentInstruction Instruction(
        long amountMinor = 1050,
        string orderNumber = OrderNumber,
        string? description = "Hosting plan, one year",
        string? language = "en",
        string returnUrl = ReturnUrl)
    {
        return new PaymentInstruction(orderNumber, amountMinor, returnUrl, description, language);
    }

    /// <summary>
    /// Builds the JSON of a payment link answer.
    /// </summary>
    /// <param name="status">The link status word.</param>
    /// <param name="id">The link id.</param>
    /// <param name="amountJson">The JSON text of the amount value, so a test can write a fraction or a string.</param>
    /// <param name="currency">The currency code.</param>
    /// <param name="reference">The merchant reference.</param>
    /// <param name="url">The payment page address.</param>
    /// <param name="updatedAt">The time of the last status change as ISO 8601 text, or <see langword="null"/>.</param>
    /// <returns>The JSON text.</returns>
    public static string Link(
        string status = "completed",
        string id = LinkId,
        string amountJson = "1050",
        string currency = "EUR",
        string reference = Reference,
        string url = PageUrl,
        string? updatedAt = null)
    {
        var updated = updatedAt is null ? string.Empty : $",\"updatedAt\":\"{updatedAt}\"";
        var head = $$$"""
            {"id":"{{{id}}}","status":"{{{status}}}","url":"{{{url}}}","reference":"{{{reference}}}",
             "merchantAccount":"AcmeTest","amount":{"currency":"{{{currency}}}","value":{{{amountJson}}}}
            """;
        return head + updated + "}";
    }

    /// <summary>
    /// Builds the JSON of a refund answer.
    /// </summary>
    /// <param name="status">The status word.</param>
    /// <param name="paymentReference">The payment reference the answer says it refunded.</param>
    /// <param name="refundReference">The reference of the refund request.</param>
    /// <returns>The JSON text.</returns>
    public static string Refund(
        string status = "received",
        string paymentReference = PspReference,
        string refundReference = RefundReference)
    {
        return $$$"""
            {"status":"{{{status}}}","pspReference":"{{{refundReference}}}",
             "paymentPspReference":"{{{paymentReference}}}","merchantAccount":"AcmeTest",
             "amount":{"currency":"EUR","value":500}}
            """;
    }

    /// <summary>
    /// Builds the JSON of an error answer.
    /// </summary>
    /// <param name="errorCode">Adyen's error code.</param>
    /// <returns>
    /// The JSON text; its message repeats a secret on purpose, so a test can prove the message is never read.
    /// </returns>
    public static string Error(string errorCode = "905")
    {
        return $$$"""
            {"status":422,"errorCode":"{{{errorCode}}}",
             "message":"echo {{{GatewayHarness.TestApiKey}}} and the request body","errorType":"validation"}
            """;
    }

    /// <summary>
    /// Computes the signature of a notification item the way Adyen's documentation describes, written out field by
    /// field and independent of the plugin's own code.
    /// </summary>
    /// <param name="hmacKey">The hexadecimal HMAC key.</param>
    /// <param name="psp">The payment reference of the event.</param>
    /// <param name="original">The original reference.</param>
    /// <param name="account">The merchant account code.</param>
    /// <param name="reference">The merchant reference.</param>
    /// <param name="value">The amount value text.</param>
    /// <param name="currency">The currency code.</param>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The success text.</param>
    /// <returns>The base64 signature.</returns>
    public static string Sign(
        string hmacKey,
        string psp,
        string original,
        string account,
        string reference,
        string value,
        string currency,
        string eventCode,
        string success)
    {
        static string Escape(string field)
        {
            return field.Replace("\\", "\\\\").Replace(":", "\\:");
        }

        var signed = string.Join(
            ":",
            new[] { psp, original, account, reference, value, currency, eventCode, success }.Select(Escape));
        using var hmac = new HMACSHA256(Convert.FromHexString(hmacKey));
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(signed)));
    }

    /// <summary>
    /// Builds the JSON of a standard webhook with one item, signed unless a signature is given.
    /// </summary>
    /// <param name="hmacKey">The key the item is signed with.</param>
    /// <param name="live">The live flag text.</param>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The success text.</param>
    /// <param name="account">The merchant account code.</param>
    /// <param name="reference">The merchant reference.</param>
    /// <param name="psp">The payment reference of the event.</param>
    /// <param name="signature">
    /// A signature to use instead of the correct one, or <see langword="null"/> to sign correctly.
    /// </param>
    /// <returns>The JSON text.</returns>
    public static string Notification(
        string hmacKey = GatewayHarness.TestHmacKey,
        string live = "false",
        string eventCode = "AUTHORISATION",
        string success = "true",
        string account = GatewayHarness.TestMerchantAccount,
        string reference = Reference,
        string psp = PspReference,
        string? signature = null)
    {
        return Envelope(live, Item(hmacKey, eventCode, success, account, reference, psp, signature));
    }

    /// <summary>
    /// Builds one notification item entry, signed unless a signature is given.
    /// </summary>
    /// <param name="hmacKey">The key the item is signed with.</param>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The success text.</param>
    /// <param name="account">The merchant account code.</param>
    /// <param name="reference">The merchant reference.</param>
    /// <param name="psp">The payment reference of the event.</param>
    /// <param name="signature">
    /// A signature to use instead of the correct one, or <see langword="null"/> to sign correctly.
    /// </param>
    /// <returns>The JSON text of the entry.</returns>
    public static string Item(
        string hmacKey,
        string eventCode,
        string success,
        string account,
        string reference,
        string psp,
        string? signature = null)
    {
        var signed = signature ?? Sign(
            hmacKey, psp, string.Empty, account, reference, "1050", "EUR", eventCode, success);
        return $$$"""
            {"NotificationRequestItem":{"additionalData":{"hmacSignature":"{{{signed}}}","expiryDate":"03/2030"},
             "amount":{"currency":"EUR","value":1050},"eventCode":"{{{eventCode}}}",
             "eventDate":"2026-11-12T10:00:00+01:00","merchantAccountCode":"{{{account}}}",
             "merchantReference":"{{{reference}}}","pspReference":"{{{psp}}}","success":"{{{success}}}"}}
            """;
    }

    /// <summary>
    /// Wraps notification item entries into a webhook body.
    /// </summary>
    /// <param name="live">The live flag text.</param>
    /// <param name="items">The entries.</param>
    /// <returns>The JSON text.</returns>
    public static string Envelope(string live, params string[] items)
    {
        var joined = string.Join(",", items);
        return $$$"""
            {"live":"{{{live}}}","notificationItems":[{{{joined}}}]}
            """;
    }

    /// <summary>
    /// Builds the call the host forwards for a webhook delivery.
    /// </summary>
    /// <param name="body">The request body text.</param>
    /// <param name="area">The area the call came through.</param>
    /// <param name="route">The declared route that matched.</param>
    /// <returns>The call.</returns>
    public static PluginCall Delivery(string body, PluginArea area = PluginArea.Callback, string route = "/webhook")
    {
        return new PluginCall
        {
            Area = area,
            Method = PluginRouteMethod.Post,
            Route = route,
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = new FakePluginHost(),
            Store = new FakePluginStore(),
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/json",
        };
    }
}
