using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// Low-level HTTP client for the Adyen Checkout API calls this plugin uses: payment links and refunds. It turns every
/// failure into an <see cref="AdyenApiException"/> and never logs or reports the API key or a response body. An answer
/// is read only up to <see cref="MaxResponseBytes"/>, and only when it comes from the host that was called; the
/// bounded call, the bounded read and the host check are the shared <see cref="PluginHttp"/>.
/// </summary>
internal sealed class AdyenApiClient : IAdyenApi
{
    /// <summary>
    /// The most bytes of an answer the client reads; the answers it expects are a few kilobytes at most.
    /// </summary>
    public const int MaxResponseBytes = 1024 * 1024;

    /// <summary>
    /// The header the API key is sent in.
    /// </summary>
    private const string ApiKeyHeader = "X-API-Key";

    /// <summary>
    /// The header that makes a repeated call a no-op at Adyen.
    /// </summary>
    private const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>
    /// The longest one call to Adyen may take before it counts as a transport failure.
    /// </summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// HTTP client used for every call to Adyen.
    /// </summary>
    private readonly HttpClient _http;

    /// <summary>
    /// The environment, key and merchant account every call is made with; the key is never written to a log or an
    /// exception message.
    /// </summary>
    private readonly AdyenClientOptions _options;

    /// <summary>
    /// The base address of the environment, without a trailing slash.
    /// </summary>
    private readonly string _baseAddress;

    /// <summary>
    /// The base address as an address: the scheme, host and port every answer must come from.
    /// </summary>
    private readonly Uri _baseUri;

    /// <summary>
    /// Structured logger; the key and bodies are never logged.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// The shared helper that bounds every call and every body read; it runs on the clock the client was given.
    /// </summary>
    private readonly PluginHttp _plugin;

    /// <summary>
    /// Initializes the client.
    /// </summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="options">The environment, key and merchant account to call with.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="clock">The clock the timeout of every call runs on.</param>
    public AdyenApiClient(HttpClient http, AdyenClientOptions options, ILogger logger, TimeProvider clock)
    {
        _http = http;
        _options = options;
        _baseAddress = AdyenEndpoints.BaseAddress(options);
        _baseUri = new Uri(_baseAddress);
        _logger = logger;
        _plugin = new PluginHttp(clock);
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenPaymentLink> CreatePaymentLinkAsync(
        PaymentInstruction instruction, string reference, AdyenCurrency currency, AdyenLinkOptions options, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(
            AdyenRequests.CreatePaymentLink(instruction, reference, currency, options, _options.MerchantAccount));
        var text = await SendAsync(
            HttpMethod.Post,
            AdyenEndpoints.PaymentLinks,
            AdyenOperation.CreatePaymentLink,
            body,
            AdyenRequestIds.ForPaymentLink(body),
            ct);
        return Read<AdyenPaymentLinkWire>(text, AdyenOperation.CreatePaymentLink).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenPaymentLink> GetPaymentLinkAsync(string linkId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, AdyenEndpoints.PaymentLink(linkId), AdyenOperation.GetPaymentLink, null, null, ct);
        return Read<AdyenPaymentLinkWire>(text, AdyenOperation.GetPaymentLink).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenPaymentLink> ExpirePaymentLinkAsync(string linkId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Patch,
            AdyenEndpoints.PaymentLink(linkId),
            AdyenOperation.ExpirePaymentLink,
            JsonSerializer.Serialize(AdyenRequests.ExpirePaymentLink()),
            null,
            ct);
        return Read<AdyenPaymentLinkWire>(text, AdyenOperation.ExpirePaymentLink).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the key, or the call could not be made.</exception>
    public async Task VerifyApiKeyAsync(CancellationToken ct)
    {
        await SendAsync(
            HttpMethod.Get,
            AdyenEndpoints.Me,
            AdyenOperation.VerifyApiKey,
            null,
            null,
            ct,
            AdyenEndpoints.ManagementBaseAddress(_options.Mode));
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenRefund> CreateRefundAsync(
        string paymentReference,
        AdyenCurrency currency,
        long amountMinor,
        string? hostRefundId,
        string idempotencyKey,
        CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(
            AdyenRequests.Refund(currency, amountMinor, _options.MerchantAccount, hostRefundId));
        var text = await SendAsync(
            HttpMethod.Post,
            AdyenEndpoints.Refunds(paymentReference),
            AdyenOperation.CreateRefund,
            body,
            idempotencyKey,
            ct);
        return Read<AdyenRefundWire>(text, AdyenOperation.CreateRefund).ToDomain();
    }

    /// <summary>
    /// Reads a success body into a wire record.
    /// </summary>
    /// <typeparam name="T">The wire record.</typeparam>
    /// <param name="text">The response body text.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <returns>The record.</returns>
    /// <exception cref="AdyenApiException">The body is not the JSON the call promises.</exception>
    private static T Read<T>(string text, AdyenOperation operation)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text)
                ?? throw new AdyenApiException(operation, AdyenFailureKind.UnreadableAnswer);
        }
        catch (JsonException)
        {
            // The parser's message can quote the body, so the cause is not carried.
            throw new AdyenApiException(operation, AdyenFailureKind.UnreadableAnswer);
        }
    }

    /// <summary>
    /// Sends an authorised call and returns the body of a success answer.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the API base address.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="idempotencyKey">The <c>Idempotency-Key</c>, or <see langword="null"/> for none.</param>
    /// <param name="ct">
    /// Cancellation token of the caller; a cancellation the caller asked for stays a cancellation.
    /// </param>
    /// <param name="baseAddress">The base address to send to; the Checkout API of the mode when <see langword="null"/>.</param>
    /// <returns>The response body text.</returns>
    /// <exception cref="AdyenApiException">
    /// Adyen answered with a failure status, answered from another host, answered with too much, or could not be
    /// reached in time.
    /// </exception>
    private async Task<string> SendAsync(
        HttpMethod method,
        string path,
        AdyenOperation operation,
        string? jsonBody,
        string? idempotencyKey,
        CancellationToken ct,
        string? baseAddress = null)
    {
        var root = baseAddress ?? _baseAddress;
        using var request = new HttpRequestMessage(method, new Uri(root + path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MediaTypeNames.Application.Json));
        request.Headers.TryAddWithoutValidation(ApiKeyHeader, _options.ApiKey);
        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation(IdempotencyHeader, idempotencyKey);
        }

        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, MediaTypeNames.Application.Json);
        }

        HttpStatusCode? status = null;
        try
        {
            using var response = await _plugin.SendAsync(_http, request, RequestTimeout, ct);
            status = response.StatusCode;
            PluginHttp.EnsureFinalHost(response, baseAddress is null ? _baseUri : new Uri(baseAddress));
            var bytes = await _plugin.ReadBoundedAsync(response, MaxResponseBytes, RequestTimeout, ct);
            var text = Encoding.UTF8.GetString(bytes);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, response.StatusCode, text);
        }
        catch (PluginHttpException fault)
        {
            throw FromFault(operation, fault.Fault, status);
        }
    }

    /// <summary>
    /// Turns a fault of the shared HTTP helper into this plugin's own exception, the one place the two are mapped.
    /// The fault carries no cause, so the log names the fault and nothing that was sent or received.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="fault">What the helper reports went wrong.</param>
    /// <param name="status">The status of the answer, or <see langword="null"/> when none had arrived.</param>
    /// <returns>The exception; only a fault about an answer that arrived carries its status.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fault"/> is not a defined fault.</exception>
    private AdyenApiException FromFault(AdyenOperation operation, PluginHttpFault fault, HttpStatusCode? status)
    {
        _logger.LogWarning("Adyen {Operation} failed: {Fault}", operation, fault);
        return fault switch
        {
            PluginHttpFault.TooLarge => new AdyenApiException(operation, AdyenFailureKind.UnreadableAnswer, status),
            PluginHttpFault.UnexpectedHost => new AdyenApiException(operation, AdyenFailureKind.RedirectedAway, status),
            PluginHttpFault.Transport => new AdyenApiException(operation, AdyenFailureKind.ConnectionFailed),
            PluginHttpFault.TimedOut => new AdyenApiException(operation, AdyenFailureKind.Timeout),
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "Unknown HTTP fault."),
        };
    }

    /// <summary>
    /// Builds the exception for a failure answer, taking only the error code from the body.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status.</param>
    /// <param name="text">
    /// The response body text; read for the error code and discarded. The code is kept only when
    /// <see cref="AdyenErrorCodes.Read"/> accepts it.
    /// </param>
    /// <returns>The exception.</returns>
    private AdyenApiException Failure(AdyenOperation operation, HttpStatusCode httpStatus, string text)
    {
        string? errorCode = null;
        try
        {
            errorCode = AdyenErrorCodes.Read(JsonSerializer.Deserialize<AdyenErrorWire>(text)?.ErrorCode);
        }
        catch (JsonException)
        {
            // An HTML or empty error page: the status alone is reported.
        }

        _logger.LogWarning(
            "Adyen {Operation} answered HTTP {Status} {ErrorCode}", operation, (int)httpStatus, errorCode);
        return new AdyenApiException(operation, FailureKindOf(httpStatus), httpStatus, errorCode);
    }

    /// <summary>
    /// Tells which kind of failure a failure status is, so a caller can tell a call worth repeating later from one
    /// that is refused.
    /// </summary>
    /// <param name="httpStatus">The failure status.</param>
    /// <returns>
    /// <see cref="AdyenFailureKind.RateLimited"/> for 429, <see cref="AdyenFailureKind.ServerError"/> for 500 and
    /// above, else <see cref="AdyenFailureKind.HttpStatus"/>.
    /// </returns>
    private static AdyenFailureKind FailureKindOf(HttpStatusCode httpStatus)
    {
        return httpStatus switch
        {
            HttpStatusCode.TooManyRequests => AdyenFailureKind.RateLimited,
            >= HttpStatusCode.InternalServerError => AdyenFailureKind.ServerError,
            _ => AdyenFailureKind.HttpStatus,
        };
    }
}
