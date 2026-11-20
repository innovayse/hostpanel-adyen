using System.Net;
using System.Net.Mime;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application;

/// <summary>
/// Receives the Adyen webhook the host forwards to the plugin's callback route. It changes one thing only: for a
/// successful authorisation of a payment this plugin created it records the payment reference Adyen reports, because a
/// refund is made against that reference and the Checkout API does not return it when a payment link is read. It never
/// decides the state of a payment: that is the host's polling of <see cref="AdyenPaymentGateway.GetStatusAsync(string, CancellationToken)"/>,
/// which always reads Adyen's own state.
/// </summary>
/// <remarks>
/// Nothing is written before every item of the delivery has passed verification: the live flag and the merchant account
/// must be those of the configured mode, and the HMAC signature must hold. An unsigned request therefore can never fill
/// the plugin's store. A payment whose merchant reference the plugin did not make is acknowledged and not recorded, so
/// the other payments of the merchant account never use up the store. Adyen retries any answer that is not 200 with
/// <c>[accepted]</c>, so an event the plugin does not act on is still acknowledged, and only a delivery that fails
/// verification, or reaches a plugin with no usable key, is refused. A delivery that cannot be recorded because the
/// store is full is answered 503, so Adyen delivers it again. The store frees a place only when an entry is older than
/// <see cref="AdyenPaymentReferenceStore.Retention"/>, which can be long after Adyen stops delivering, so a payment
/// authorised while the store is full may never be recorded and its refund then has to be made in the Customer Area.
/// Recording is ordered and serialised as <see cref="AdyenPaymentReferenceStore"/> describes.
/// </remarks>
internal sealed class AdyenWebhookEndpoint
{
    /// <summary>
    /// The callback path declared in <c>plugin.json</c> under <c>api.callbacks</c>; the host serves it at
    /// <c>/api/plugins/adyen/callback/webhook</c>.
    /// </summary>
    public const string Route = "/webhook";

    /// <summary>
    /// The most items one delivery may hold. Adyen groups a handful at most, so a longer list is not from Adyen, and
    /// the cap keeps one request from making the plugin verify and write without limit.
    /// </summary>
    public const int MaxItems = 10;

    /// <summary>
    /// The most bytes a delivery body may have. It is the plugin's own bound, far above the few kilobytes Adyen sends
    /// for a handful of items, and it is checked before the body is read as JSON, so a request nobody has verified yet
    /// cannot make the plugin parse an arbitrarily large document.
    /// </summary>
    public const int MaxBodyBytes = 256 * 1024;

    /// <summary>
    /// The media type of every answer: Adyen reads only the status and the acknowledgement text.
    /// </summary>
    private const string TextPlain = MediaTypeNames.Text.Plain + "; charset=utf-8";

    /// <summary>
    /// The acknowledgement body Adyen waits for before it stops redelivering a notification.
    /// </summary>
    private const string Acknowledged = "[accepted]";

    /// <summary>
    /// The body of a delivery that failed verification; it names nothing about why, so it teaches nothing.
    /// </summary>
    private const string Refused = "Invalid notification";

    /// <summary>
    /// The body answered when the plugin has no merchant account or HMAC key and so can verify nothing.
    /// </summary>
    private const string NotConfigured = "Webhook is not configured";

    /// <summary>
    /// The body answered when the plugin cannot record any more payments for now.
    /// </summary>
    private const string StoreFull = "Try again later";

    /// <summary>
    /// The error code of the problem answered for a call that is not the declared route.
    /// </summary>
    private const string RouteNotFoundCode = "route_not_found";

    /// <summary>
    /// The environment the plugin is set to; a notification of the other one is refused.
    /// </summary>
    private readonly AdyenMode _mode;

    /// <summary>
    /// The merchant account of the mode, or null when none is saved.
    /// </summary>
    private readonly string? _merchantAccount;

    /// <summary>
    /// The HMAC key of the mode, as hexadecimal text, or null when none is saved.
    /// </summary>
    private readonly string? _hmacKey;

    /// <summary>
    /// Reads the body of the delivery.
    /// </summary>
    private readonly IAdyenNotificationReader _reader;

    /// <summary>
    /// Keeps the payment references.
    /// </summary>
    private readonly AdyenPaymentReferenceStore _references;

    /// <summary>
    /// Structured logger; it never receives a header, a body or a key.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdyenWebhookEndpoint"/> class.
    /// </summary>
    /// <param name="mode">The environment the plugin is set to.</param>
    /// <param name="merchantAccount">The merchant account of the mode, or null when none is saved.</param>
    /// <param name="hmacKey">The HMAC key of the mode as hexadecimal text, or null when none is saved.</param>
    /// <param name="reader">Reads the body of a delivery.</param>
    /// <param name="references">Keeps the payment references.</param>
    /// <param name="logger">Structured logger.</param>
    public AdyenWebhookEndpoint(
        AdyenMode mode,
        string? merchantAccount,
        string? hmacKey,
        IAdyenNotificationReader reader,
        AdyenPaymentReferenceStore references,
        ILogger logger)
    {
        _mode = mode;
        _merchantAccount = merchantAccount;
        _hmacKey = hmacKey;
        _reader = reader;
        _references = references;
        _logger = logger;
    }

    /// <summary>
    /// Answers one delivery.
    /// </summary>
    /// <param name="call">The callback call the host forwarded: raw body and headers.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A raw reply: 200 with the acknowledgement for an accepted delivery, 400 for a refused one, 503 when the store is
    /// full.
    /// </returns>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (call.Area != PluginArea.Callback || call.Method != PluginRouteMethod.Post || call.Route != Route)
        {
            // The host only forwards declared callback routes; this guards a call made some other way.
            return PluginReply.Problem((int)HttpStatusCode.NotFound, RouteNotFoundCode);
        }

        if (_merchantAccount is not { } account
            || _hmacKey is not { } key
            || !AdyenWebhookSignature.IsWellFormedKey(key))
        {
            _logger.LogWarning(
                "An Adyen webhook arrived but the {Mode} mode has no usable merchant account and HMAC key, so it "
                + "cannot be verified",
                _mode);
            return Text(HttpStatusCode.BadRequest, NotConfigured);
        }

        if (call.Body.Length > MaxBodyBytes)
        {
            _logger.LogWarning(
                "An Adyen webhook was refused: its body is larger than the {Limit} bytes allowed", MaxBodyBytes);
            return Text(HttpStatusCode.BadRequest, Refused);
        }

        var items = _reader.Read(call.Body.Span);
        if (items is null
            || items.Count == 0
            || items.Count > MaxItems
            || !items.All(item => IsVerified(item, account, key)))
        {
            _logger.LogWarning(
                "An Adyen webhook was refused: it is unreadable, holds no item or too many, or an item is not of the "
                + "{Mode} mode and merchant account or has no valid signature",
                _mode);
            return Text(HttpStatusCode.BadRequest, Refused);
        }

        foreach (var item in items.Where(IsToReport))
        {
            LogReported(item);
        }

        foreach (var item in items.Where(IsToRecord))
        {
            var outcome = await _references.RecordAsync(
                item.MerchantReference ?? string.Empty, item.PspReference ?? string.Empty, ct);
            if (outcome == AdyenRecordOutcome.StoreFull)
            {
                _logger.LogWarning("An Adyen authorisation could not be recorded because the plugin store is full");
                return Text(HttpStatusCode.ServiceUnavailable, StoreFull);
            }

            LogOutcome(outcome);
        }

        return Text(HttpStatusCode.OK, Acknowledged);
    }

    /// <summary>
    /// Builds a plain text answer.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The text.</param>
    /// <returns>The raw reply.</returns>
    private static PluginReply Text(HttpStatusCode status, string body)
    {
        return PluginReply.Raw((int)status, Encoding.UTF8.GetBytes(body), TextPlain);
    }

    /// <summary>
    /// Logs what recording an item came to, when there is anything to say. The full store ends the delivery before this
    /// is called, so it is not a case here.
    /// </summary>
    /// <param name="outcome">How the attempt ended.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="outcome"/> is not a defined outcome.</exception>
    private void LogOutcome(AdyenRecordOutcome outcome)
    {
        switch (outcome)
        {
            case AdyenRecordOutcome.Recorded:
            case AdyenRecordOutcome.AlreadyRecorded:
            case AdyenRecordOutcome.StoreFull:
                return;
            case AdyenRecordOutcome.Conflict:
                _logger.LogWarning(
                    "An Adyen authorisation named a second payment reference for a payment that already has one, so it "
                    + "was ignored");
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown record outcome.");
        }
    }

    /// <summary>Tells whether a verified item is an event the plugin only reports: it records nothing for it.</summary>
    /// <param name="item">The verified item.</param>
    /// <returns><see langword="true"/> for a refund, a cancellation, a chargeback, a request for information or a stored method.</returns>
    private static bool IsToReport(AdyenNotification item)
    {
        return AdyenWire.ReadEventCode(item.EventCode) is not (AdyenEventCode.Unknown or AdyenEventCode.Authorisation);
    }

    /// <summary>
    /// Logs a reported event. The host has no way to receive it, so the log is the record: a chargeback, a request for
    /// information and a refund or cancellation that did not succeed are warnings. Only the event code, the outcome and
    /// the merchant reference of this plugin's own links are logged, never text from the notification.
    /// </summary>
    /// <param name="item">The verified item.</param>
    private void LogReported(AdyenNotification item)
    {
        var code = AdyenWire.ReadEventCode(item.EventCode);
        var attention = code is AdyenEventCode.Chargeback
            or AdyenEventCode.NotificationOfChargeback
            or AdyenEventCode.RequestForInformation
            || (code is AdyenEventCode.Refund or AdyenEventCode.Cancellation && item.Success != true);
        _logger.Log(
            attention ? LogLevel.Warning : LogLevel.Information,
            "An Adyen {EventCode} notification arrived for merchant reference {MerchantReference}, success {Success}",
            code,
            AdyenPaymentReferences.IsOwn(item.MerchantReference) ? item.MerchantReference : null,
            item.Success);
    }

    /// <summary>
    /// Tells whether a verified item is a successful authorisation of a payment this plugin created.
    /// </summary>
    /// <param name="item">The notification item.</param>
    /// <returns><see langword="true"/> when its payment reference is to be recorded.</returns>
    private static bool IsToRecord(AdyenNotification item)
    {
        return item.IsSuccessfulAuthorisation()
            && AdyenPaymentReferences.IsOwn(item.MerchantReference)
            && !string.IsNullOrWhiteSpace(item.PspReference);
    }

    /// <summary>
    /// Tells whether an item belongs to this mode and merchant account and carries a valid signature.
    /// </summary>
    /// <param name="item">The notification item.</param>
    /// <param name="merchantAccount">The merchant account of the mode.</param>
    /// <param name="hmacKey">The HMAC key of the mode.</param>
    /// <returns><see langword="true"/> when the item can be acted on.</returns>
    private bool IsVerified(AdyenNotification item, string merchantAccount, string hmacKey)
    {
        return item.Live == (_mode == AdyenMode.Live)
            && string.Equals(item.MerchantAccountCode, merchantAccount, StringComparison.Ordinal)
            && AdyenWebhookSignature.IsValid(item, hmacKey);
    }
}
