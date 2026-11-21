using System.Net;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application;

/// <summary>
/// Adyen payment gateway plugin. A payment is an Adyen payment link the payer completes on Adyen's own hosted payment
/// page; the plugin reads the link when the host asks for the status, expires it while it is unpaid, and refunds the
/// payment on request. Settlement is the host's polling of <see cref="GetStatusAsync(string, CancellationToken)"/>, which always reads Adyen's own
/// state. The plugin also answers one webhook route, but only to record the payment reference Adyen reports for a
/// successful authorisation. The Checkout API does not return it when a link is read, and it is the transaction id the
/// host keeps and refunds with, so a paid link is reported paid once its reference is recorded. Configured from the admin Integrations page through the <c>integration:adyen:*</c> settings.
/// </summary>
public sealed class AdyenPaymentGateway : PaymentGatewayBase, IPaymentCancelPlugin, IPluginEndpoints, IPluginStatus
{
    /// <summary>
    /// The plugin id as declared in plugin.json.
    /// </summary>
    public const string PluginId = "adyen";

    /// <summary>
    /// The currency used until an administrator picks another, so a fresh install charges nothing unexpected.
    /// </summary>
    private const string DefaultCurrency = "EUR";

    /// <summary>
    /// Structured logger, also passed through to the API client.
    /// </summary>
    private readonly ILogger<AdyenPaymentGateway> _logger;

    /// <summary>
    /// HTTP client used for every call to Adyen.
    /// </summary>
    private readonly HttpClient _http;

    /// <summary>
    /// The clock a payment's age is measured with, to tell a payment whose reference has aged out of the store from one
    /// whose reference never arrived. It is also the clock the timeout of every call to Adyen runs on.
    /// </summary>
    private readonly TimeProvider _clock;

    /// <summary>
    /// The payment references the webhook recorded in the plugin's own store, which a refund needs.
    /// </summary>
    private readonly AdyenPaymentReferenceStore _references;

    /// <summary>
    /// Looks for a payment link in the other mode when the current one does not know it, and refuses one key given to both modes.
    /// </summary>
    private readonly AdyenOtherModeCheck _otherModes;

    /// <summary>
    /// Initializes the gateway; called by the plugin activator through its public constructor.
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    /// <param name="store">The plugin's own store, which the host provides to a plugin that asks for it.</param>
    public AdyenPaymentGateway(
        IConfiguration configuration,
        ILogger<AdyenPaymentGateway> logger,
        IHttpClientFactory httpClientFactory,
        IPluginStore store)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId), store, TimeProvider.System)
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client and clock. Internal on purpose, so the activator
    /// only ever sees the factory constructor (a bare <see cref="HttpClient"/> is not registered for injection).
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for Adyen calls.</param>
    /// <param name="store">The plugin's own store.</param>
    /// <param name="clock">
    /// The clock the age of a recorded payment reference is measured with and the call timeout runs on.
    /// </param>
    internal AdyenPaymentGateway(
        IConfiguration configuration,
        ILogger<AdyenPaymentGateway> logger,
        HttpClient httpClient,
        IPluginStore store,
        TimeProvider clock)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
        _clock = clock;
        _references = new AdyenPaymentReferenceStore(store, clock);
        _otherModes = new AdyenOtherModeCheck(Setting, CreateClient);
    }

    /// <inheritdoc/>
    public string CurrencyCode => ConfiguredCurrency().Numeric;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// The return URL is not an absolute https address, or the order number is empty or too long to become the
    /// reference of a payment link.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not above zero.</exception>
    /// <exception cref="AdyenApiException">
    /// Adyen refused the call, could not be reached, or answered with a link that has no id or a page that is not
    /// Adyen's.
    /// </exception>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // https only: the payer is sent back to this address, so it must not travel in clear.
        if (!Uri.TryCreate(instruction.ReturnUrl, UriKind.Absolute, out var returnUri)
            || returnUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The return URL must be an absolute https address.", nameof(instruction));
        }

        var reference = AdyenPaymentReferences.ForOrder(instruction.OrderNumber);
        RequirePositiveAmount(instruction.AmountMinor, nameof(instruction));

        var link = await CreateClient().CreatePaymentLinkAsync(instruction, reference, ConfiguredCurrency(), ReadLinkOptions(), ct);

        // The payer is sent to whatever address Adyen names; only an Adyen address may be handed to the host.
        if (link.Id is not { Length: > 0 } id || link.Url is not { } url || !AdyenHosts.IsAdyenHttpsUrl(url))
        {
            throw new AdyenApiException(AdyenOperation.CreatePaymentLink, AdyenFailureKind.LinkNotUsable);
        }

        return new PaymentSession(id, url);
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenRefusalException">
    /// Adyen does not know the link under the environment of the mode, but does under the other mode's, or a setting is
    /// missing or unusable.
    /// </exception>
    /// <exception cref="AdyenApiException">
    /// Adyen refused the call, or the look under the other mode's key, for a reason other than a missing link, or could
    /// not be reached.
    /// </exception>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        try
        {
            var link = await CreateClient().GetPaymentLinkAsync(gatewayOrderId, ct);
            var paymentReference = AdyenPaymentLinkStatusMapper.IsPaid(link)
                ? await RecordedReferenceAsync(link, ct)
                : null;
            return AdyenPaymentLinkStatusMapper.Map(link, gatewayOrderId, paymentReference, _logger);
        }
        catch (AdyenApiException ex) when (ex.HttpStatus == HttpStatusCode.NotFound)
        {
            await _otherModes.ThrowWhenInTheOtherModeAsync(ConfiguredMode(), gatewayOrderId, ct);

            // The link is unknown to Adyen: treated as declined, like a payment that never completed.
            return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, ex.ErrorCode);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenRefusalException">
    /// Adyen does not know the link under the environment of the mode but does under the other mode's, the answer is
    /// for another link, or a setting is missing or unusable.
    /// </exception>
    /// <exception cref="AdyenApiException">
    /// Adyen refused the call for a reason other than a missing link, or could not be reached.
    /// </exception>
    public async Task<PaymentCancelResult> CancelPaymentAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        var client = CreateClient();

        AdyenPaymentLink link;
        try
        {
            link = await client.GetPaymentLinkAsync(gatewayOrderId, ct);
        }
        catch (AdyenApiException ex) when (ex.HttpStatus == HttpStatusCode.NotFound)
        {
            await _otherModes.ThrowWhenInTheOtherModeAsync(ConfiguredMode(), gatewayOrderId, ct);

            // A link Adyen does not know holds nothing to cancel.
            return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, null);
        }

        RequireLinkFor(link, gatewayOrderId);
        if (OutcomeOf(link) is { } outcome)
        {
            return outcome;
        }

        try
        {
            var expired = await client.ExpirePaymentLinkAsync(gatewayOrderId, ct);
            RequireLinkFor(expired, gatewayOrderId);
            if (AdyenWire.ReadLinkStatus(expired.Status) != AdyenLinkStatus.Expired)
            {
                throw new AdyenApiException(AdyenOperation.ExpirePaymentLink, AdyenFailureKind.ExpireNotConfirmed);
            }

            return new PaymentCancelResult(PaymentCancelOutcome.Cancelled, link.Id);
        }
        catch (AdyenApiException ex) when (ex.HttpStatus == HttpStatusCode.UnprocessableEntity)
        {
            // Adyen refused the update. The payer may have paid between the read and the update, which only the link
            // itself can tell; a link that is still active after all means the refusal was something else.
            var current = await client.GetPaymentLinkAsync(gatewayOrderId, ct);
            RequireLinkFor(current, gatewayOrderId);
            if (OutcomeOf(current) is { } settled)
            {
                return settled;
            }

            throw;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// This overload carries no refund id, so every call gets a fresh <c>Idempotency-Key</c>: two refunds of the same
    /// amount are both legitimate. The host calls <see cref="RefundAsync(RefundInstruction, CancellationToken)"/>
    /// instead.
    /// </remarks>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        return await RefundCoreAsync(gatewayOrderId, amountMinor, null, 0, null, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host's <see cref="RefundInstruction.RefundId"/> is kept at Adyen as the refund's reference and is also the
    /// idempotency key: Adyen answers a repeated key with the answer of the first call, so a retry returns the same
    /// refund reference and never refunds twice. The Checkout API offers no list of refunds, so the key is the only
    /// guard a retry has. Adyen keeps a key for 7 to 14 days after its first submission; a retry after that is a new
    /// refund request. Adyen still refuses a refund beyond what the payment captured, and the plugin refuses one beyond
    /// what the link was paid for together with <see cref="RefundInstruction.AlreadyRefundedMinor"/>.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // A blank id would protect nothing and share one key between every refund that carries none, so it is refused
        // before any call.
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.RefundId);
        ArgumentOutOfRangeException.ThrowIfNegative(instruction.AlreadyRefundedMinor);
        return await RefundCoreAsync(
            instruction.GatewayOrderId,
            instruction.AmountMinor,
            instruction.RefundId,
            instruction.AlreadyRefundedMinor,
            instruction.TransactionId,
            ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the API credential behind the key of the current mode from the Management API, which proves the key works.
    /// A key Adyen refuses is unavailable; a key that works for payments but lacks the Management API role is degraded,
    /// since its permissions could not be checked. The report is a fixed sentence, never text from Adyen.
    /// </remarks>
    public async Task<PluginStatusReport> GetStatusAsync(CancellationToken ct)
    {
        IAdyenApi client;
        try
        {
            client = CreateClient();
        }
        catch (AdyenRefusalException)
        {
            // CreateClient refuses a mode that is unreadable or a mode without its key, merchant account or live prefix.
            return new PluginStatusReport(PluginHealth.Unavailable, "The mode, the API key, the merchant account or the live URL prefix is missing or not valid.");
        }

        try
        {
            await client.VerifyApiKeyAsync(ct);
        }
        catch (AdyenApiException ex)
        {
            _logger.LogWarning("The Adyen connection check failed with HTTP status {Status}", (int?)ex.HttpStatus);
            return ex.HttpStatus switch
            {
                HttpStatusCode.Unauthorized => new PluginStatusReport(PluginHealth.Unavailable, "Adyen does not accept the API key for this mode."),
                HttpStatusCode.Forbidden => new PluginStatusReport(
                    PluginHealth.Degraded, "The API key is accepted but may not read its own credential, so its roles could not be checked."),
                _ => new PluginStatusReport(PluginHealth.Unavailable, "Adyen could not be reached or answered with an error."),
            };
        }

        var keys = AdyenConfigKeys.For(ConfiguredMode());
        return Setting(keys.HmacKey) is null
            ? new PluginStatusReport(PluginHealth.Degraded, "Connected, but the HMAC key of this mode is not set, so webhooks are not verified.")
            : new PluginStatusReport(PluginHealth.Healthy, "Connected to Adyen.");
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenRefusalException">The plugin is set to an unknown mode.</exception>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        // The settings are read per call, since the administrator may change them while the plugin is loaded.
        var mode = ConfiguredMode();
        var keys = AdyenConfigKeys.For(mode);
        var endpoint = new AdyenWebhookEndpoint(
            mode,
            Setting(keys.MerchantAccount),
            Setting(keys.HmacKey),
            new AdyenNotificationReader(),
            _references,
            _logger);
        return await endpoint.HandleAsync(call, ct);
    }

    /// <summary>
    /// Refuses an amount that is not above zero.
    /// </summary>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="paramName">The name of the parameter the amount came in.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is zero or negative.</exception>
    private static void RequirePositiveAmount(long amountMinor, string paramName)
    {
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(paramName, amountMinor, "An amount must be positive.");
        }
    }

    /// <summary>
    /// Refuses an answer that is not for the payment link that was asked about.
    /// </summary>
    /// <param name="link">The answer.</param>
    /// <param name="requestedId">The link id that was asked about.</param>
    /// <exception cref="AdyenRefusalException">The answer carries another link id.</exception>
    private static void RequireLinkFor(AdyenPaymentLink link, string requestedId)
    {
        if (!link.IsFor(requestedId))
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.AnswerForAnotherLink,
                "Adyen: the answer is not for the payment link that was asked for, so it is not acted on.");
        }
    }

    /// <summary>
    /// Works out how the cancellation of a link ends when nothing needs to be sent: it is expired, or it can no longer
    /// be expired.
    /// </summary>
    /// <param name="link">The payment link as Adyen reports it.</param>
    /// <returns>The result, or <see langword="null"/> when the link is active and so can be expired.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The status read from the link is not a defined status.</exception>
    private static PaymentCancelResult? OutcomeOf(AdyenPaymentLink link)
    {
        var status = AdyenWire.ReadLinkStatus(link.Status);
        return status switch
        {
            AdyenLinkStatus.Active => null,
            AdyenLinkStatus.Expired => new PaymentCancelResult(PaymentCancelOutcome.AlreadyCancelled, link.Id),
            AdyenLinkStatus.Completed
                or AdyenLinkStatus.Paid
                or AdyenLinkStatus.PaymentPending
                or AdyenLinkStatus.Unknown => new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, link.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(link), status, "Unknown Adyen link status."),
        };
    }

    /// <summary>
    /// Refunds a paid payment.
    /// </summary>
    /// <param name="gatewayOrderId">The Adyen payment link id.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="hostRefundId">
    /// The host's stable refund id, or <see langword="null"/> when the caller has none.
    /// </param>
    /// <param name="alreadyRefundedMinor">
    /// What the host has already recorded as refunded through the payment before this refund.
    /// </param>
    /// <param name="transactionId">
    /// The transaction id the host kept from the status read, or <see langword="null"/> when it holds none.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Adyen's reference of the refund request; the same one on a repeat under the same host refund id.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="AdyenRefusalException">
    /// The answer is for another link, the link is not paid, is in a currency this plugin does not charge in, holds no
    /// readable amount, would be refunded for more than it was paid, or the webhook has not yet recorded the payment
    /// reference.
    /// </exception>
    /// <exception cref="AdyenApiException">
    /// Adyen refused the refund or could not be reached, or did not accept it.
    /// </exception>
    private async Task<string> RefundCoreAsync(
        string gatewayOrderId,
        long amountMinor,
        string? hostRefundId,
        long alreadyRefundedMinor,
        string? transactionId,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        RequirePositiveAmount(amountMinor, nameof(amountMinor));

        var client = CreateClient();
        var link = await client.GetPaymentLinkAsync(gatewayOrderId, ct);
        RequireLinkFor(link, gatewayOrderId);
        if (!AdyenPaymentLinkStatusMapper.IsPaid(link))
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.LinkNotPaid, "Adyen: the payment link is not paid, so it cannot be refunded.");
        }

        var currency = AdyenCurrencies.FromAlpha(link.CurrencyCode)
            ?? throw new AdyenRefusalException(
                AdyenFailureKind.UnsupportedCurrency,
                "Adyen: the payment link is in a currency this plugin does not charge in, so it cannot be refunded.");
        var paidMinor = link.AmountMinor
            ?? throw new AdyenRefusalException(
                AdyenFailureKind.AmountUnreadable,
                "Adyen: the payment link holds no amount that can be read, so it cannot be refunded.");

        // Written as subtractions so that no sum can overflow. Adyen refuses a refund beyond the payment as well.
        if (amountMinor > paidMinor || alreadyRefundedMinor > paidMinor - amountMinor)
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.RefundExceedsPayment,
                "Adyen: the refund would exceed what the payment link was paid for.");
        }

        var paymentReference = ReportedPaymentReference(transactionId, gatewayOrderId)
            ?? await FindPaymentReferenceAsync(link, ct);
        var key = hostRefundId is null ? AdyenRequestIds.ForRefund() : AdyenRequestIds.ForRefund(hostRefundId);
        var refund = await client.CreateRefundAsync(paymentReference, currency, amountMinor, hostRefundId, key, ct);
        var status = AdyenWire.ReadRefundStatus(refund.Status);
        if (string.IsNullOrEmpty(refund.Id)
            || !string.Equals(refund.PaymentId, paymentReference, StringComparison.Ordinal)
            || status != AdyenRefundStatus.Received)
        {
            _logger.LogWarning(
                "Adyen refund of payment link {LinkId} ended with status {Status}", gatewayOrderId, status);
            throw new AdyenApiException(AdyenOperation.CreateRefund, AdyenFailureKind.RefundNotAccepted);
        }

        return refund.Id;
    }

    /// <summary>
    /// Picks the payment reference out of the transaction id the host kept. A payment recorded by a plugin version that
    /// reported the link id as its transaction id, or one the host holds no id for, has none to give.
    /// </summary>
    /// <param name="transactionId">The transaction id the host kept, or <see langword="null"/>.</param>
    /// <param name="gatewayOrderId">The Adyen payment link id.</param>
    /// <returns>The payment reference, or <see langword="null"/> when the id is blank or is the link id.</returns>
    private static string? ReportedPaymentReference(string? transactionId, string gatewayOrderId)
    {
        return string.IsNullOrWhiteSpace(transactionId)
            || string.Equals(transactionId, gatewayOrderId, StringComparison.Ordinal)
            ? null
            : transactionId;
    }

    /// <summary>
    /// Reads the payment reference the webhook recorded for a payment link.
    /// </summary>
    /// <param name="link">The payment link.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The payment reference, or <see langword="null"/> when the link carries no merchant reference or none is recorded.
    /// </returns>
    private async Task<string?> RecordedReferenceAsync(AdyenPaymentLink link, CancellationToken ct)
    {
        return string.IsNullOrWhiteSpace(link.Reference) ? null : await _references.FindAsync(link.Reference, ct);
    }

    /// <summary>
    /// Reads the payment reference the webhook recorded for a paid payment link.
    /// </summary>
    /// <param name="link">The paid payment link.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment reference.</returns>
    /// <exception cref="AdyenRefusalException">
    /// The link carries no merchant reference; or no payment reference was recorded for it and the payment is older
    /// than the plugin keeps a reference for; or none was recorded and the payment is younger, which is a state that
    /// ends when Adyen's webhook arrives.
    /// </exception>
    private async Task<string> FindPaymentReferenceAsync(AdyenPaymentLink link, CancellationToken ct)
    {
        var recorded = await RecordedReferenceAsync(link, ct);
        if (!string.IsNullOrWhiteSpace(recorded))
        {
            return recorded;
        }

        if (string.IsNullOrWhiteSpace(link.Reference))
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.LinkWithoutReference,
                "Adyen: the payment link carries no reference, so its payment cannot be found.");
        }

        // The link says when it was paid. Past the retention the reference has been removed on purpose, and waiting for
        // the webhook would never help, so that payment gets its own answer.
        if (link.UpdatedAt is { } paidAt && _clock.GetUtcNow() - paidAt >= AdyenPaymentReferenceStore.Retention)
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.PaymentReferenceExpired,
                $"Adyen: this payment is older than the {AdyenPaymentReferenceStore.Retention.TotalDays} days the "
                + "plugin keeps a payment reference for, so it cannot be refunded from here. Refund it in the Adyen "
                + "Customer Area.");
        }

        throw new AdyenRefusalException(
            AdyenFailureKind.PaymentReferenceMissing,
            "Adyen: the payment reference of this payment has not been received through the webhook, so it cannot be "
            + "refunded yet. Check that the webhook of the merchant account points at this plugin's callback address.");
    }

    /// <summary>Reads the choices the administrator may have saved for every payment link.</summary>
    /// <returns>The options; every blank setting keeps Adyen's own default.</returns>
    private AdyenLinkOptions ReadLinkOptions()
    {
        return AdyenLinkOptions.FromSettings(
            Setting(AdyenConfigKeys.LinkExpiryDays),
            Setting(AdyenConfigKeys.AllowedPaymentMethods),
            Setting(AdyenConfigKeys.BlockedPaymentMethods),
            _clock.GetUtcNow());
    }

    /// <summary>
    /// Gets the low-level client for the plugin's current mode.
    /// </summary>
    /// <returns>A configured <see cref="IAdyenApi"/>.</returns>
    /// <exception cref="AdyenRefusalException">
    /// The mode setting is not understood, or the settings of the mode are missing or unusable.
    /// </exception>
    private IAdyenApi CreateClient()
    {
        return CreateClient(ConfiguredMode());
    }

    /// <summary>
    /// Gets the low-level client for one mode. It holds no state beyond the settings, so it is built per call and a
    /// changed setting takes effect at once. This is the only place a client is built.
    /// </summary>
    /// <param name="mode">The mode whose settings authorise the calls.</param>
    /// <returns>A configured <see cref="IAdyenApi"/>.</returns>
    /// <exception cref="AdyenRefusalException">
    /// The settings of the mode are missing or unusable, or the same API key is saved for both modes.
    /// </exception>
    private IAdyenApi CreateClient(AdyenMode mode)
    {
        var keys = AdyenConfigKeys.For(mode);
        var apiKey = RequiredSetting(keys.ApiKey);
        var merchantAccount = RequiredSetting(keys.MerchantAccount);
        var liveUrlPrefix = mode == AdyenMode.Live ? RequiredSetting(AdyenConfigKeys.LiveUrlPrefix) : null;

        // An Adyen key carries no marker of its environment, so the one thing that can be checked before a call is that
        // the two modes are not given the same key. The message names the settings, never the key.
        if (_otherModes.SharesTheKeyWithTheOtherMode(mode, apiKey))
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.SameKeyForBothModes,
                $"Adyen: the '{AdyenConfigKeys.TestApiKey}' and '{AdyenConfigKeys.LiveApiKey}' settings hold the same "
                + "key, so the environments cannot be told apart.");
        }

        var options = new AdyenClientOptions(mode, apiKey, merchantAccount, liveUrlPrefix);
        return new AdyenApiClient(_http, options, _logger, _clock);
    }

    /// <summary>
    /// Reads a setting, without the spaces a pasted value often carries.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when the setting is empty.</returns>
    private string? Setting(string key)
    {
        var value = GetConfig(key)?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// Reads a required setting, throwing when it is not configured.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The trimmed value.</returns>
    /// <exception cref="AdyenRefusalException">The setting is missing or empty.</exception>
    private string RequiredSetting(string key)
    {
        return Setting(key) ?? throw new AdyenRefusalException(
            AdyenFailureKind.SettingMissing, $"Adyen: '{key}' setting is required.");
    }

    /// <summary>
    /// Reads the <c>mode</c> setting; an empty one means test, so a half set up plugin moves no real money.
    /// </summary>
    /// <returns>The mode.</returns>
    /// <exception cref="AdyenRefusalException">The setting holds something other than a mode word.</exception>
    private AdyenMode ConfiguredMode()
    {
        return AdyenModes.Read(Setting(AdyenConfigKeys.Mode))
            ?? throw new AdyenRefusalException(
                AdyenFailureKind.SettingInvalid,
                $"Adyen: the '{AdyenConfigKeys.Mode}' setting must be '{AdyenModes.NameOf(AdyenMode.Test)}' or "
                + $"'{AdyenModes.NameOf(AdyenMode.Live)}'.");
    }

    /// <summary>
    /// Reads the <c>currency</c> setting, defaulting to euros.
    /// </summary>
    /// <returns>The currency.</returns>
    /// <exception cref="AdyenRefusalException">The setting names a currency this plugin does not charge in.</exception>
    private AdyenCurrency ConfiguredCurrency()
    {
        var alpha = Setting(AdyenConfigKeys.Currency) ?? DefaultCurrency;
        return AdyenCurrencies.FromAlpha(alpha)
            ?? throw new AdyenRefusalException(
                AdyenFailureKind.UnsupportedCurrency,
                $"Adyen: '{alpha}' is not a currency this plugin charges in.");
    }
}
