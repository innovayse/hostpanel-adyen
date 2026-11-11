using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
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
/// failure into an <see cref="AdyenApiException"/> and never logs or reports the API key or a response body.
/// </summary>
internal sealed class AdyenApiClient : IAdyenApi
{
    /// <summary>The header the API key is sent in.</summary>
    private const string ApiKeyHeader = "X-API-Key";

    /// <summary>The header that makes a repeated call a no-op at Adyen.</summary>
    private const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>The longest one call to Adyen may take before it counts as a transport failure.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How the JSON answers of Adyen are read: property names are given on the wire records.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>HTTP client used for every call to Adyen.</summary>
    private readonly HttpClient _http;

    /// <summary>The environment, key and merchant account every call is made with; the key is never written to a log or an exception message.</summary>
    private readonly AdyenClientOptions _options;

    /// <summary>The base address of the environment, without a trailing slash.</summary>
    private readonly string _baseAddress;

    /// <summary>Structured logger; the key and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="options">The environment, key and merchant account to call with.</param>
    /// <param name="logger">Structured logger.</param>
    public AdyenApiClient(HttpClient http, AdyenClientOptions options, ILogger logger)
    {
        _http = http;
        _options = options;
        _baseAddress = AdyenEndpoints.BaseAddress(options);
        _logger = logger;
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenPaymentLink> CreatePaymentLinkAsync(PaymentInstruction instruction, AdyenCurrency currency, CancellationToken ct)
    {
        var body = AdyenRequests.CreatePaymentLink(instruction, currency, _options.MerchantAccount);
        var text = await SendAsync(HttpMethod.Post, AdyenEndpoints.PaymentLinks, AdyenOperation.CreatePaymentLink, body, AdyenRequestIds.ForPaymentLink(body), ct);
        return Read<AdyenPaymentLinkWire>(text, AdyenOperation.CreatePaymentLink).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenPaymentLink> GetPaymentLinkAsync(string linkId, CancellationToken ct)
    {
        var text = await SendAsync(HttpMethod.Get, AdyenEndpoints.PaymentLink(linkId), AdyenOperation.GetPaymentLink, null, null, ct);
        return Read<AdyenPaymentLinkWire>(text, AdyenOperation.GetPaymentLink).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenPaymentLink> ExpirePaymentLinkAsync(string linkId, CancellationToken ct)
    {
        var text = await SendAsync(HttpMethod.Patch, AdyenEndpoints.PaymentLink(linkId), AdyenOperation.ExpirePaymentLink, AdyenRequests.ExpirePaymentLink(), null, ct);
        return Read<AdyenPaymentLinkWire>(text, AdyenOperation.ExpirePaymentLink).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenRefund> CreateRefundAsync(
        string paymentReference, AdyenCurrency currency, long amountMinor, string? hostRefundId, string idempotencyKey, CancellationToken ct)
    {
        var body = AdyenRequests.Refund(currency, amountMinor, _options.MerchantAccount, hostRefundId);
        var text = await SendAsync(HttpMethod.Post, AdyenEndpoints.Refunds(paymentReference), AdyenOperation.CreateRefund, body, idempotencyKey, ct);
        return Read<AdyenRefundWire>(text, AdyenOperation.CreateRefund).ToDomain();
    }

    /// <summary>Sends an authorised call and returns the body of a success answer.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the API base address.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="idempotencyKey">The <c>Idempotency-Key</c>, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancellation token of the caller; a cancellation the caller asked for stays a cancellation.</param>
    /// <returns>The response body text.</returns>
    /// <exception cref="AdyenApiException">Adyen answered with a failure status, or could not be reached in time.</exception>
    private async Task<string> SendAsync(
        HttpMethod method, string path, AdyenOperation operation, string? jsonBody, string? idempotencyKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(_baseAddress + path));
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

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.SendAsync(request, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, response.StatusCode, text);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Only the timeout fired: the caller did not cancel.
            _logger.LogWarning("Adyen {Operation} timed out", operation);
            throw new AdyenApiException(operation, null, null, ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("Adyen {Operation} could not reach Adyen: {Reason}", operation, ex.GetType().Name);
            throw new AdyenApiException(operation, null, null, ex);
        }
    }

    /// <summary>Builds the exception for a failure answer, taking only the error code from the body.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status.</param>
    /// <param name="text">The response body text; read for the error code and discarded.</param>
    /// <returns>The exception.</returns>
    private AdyenApiException Failure(AdyenOperation operation, HttpStatusCode httpStatus, string text)
    {
        string? errorCode = null;
        try
        {
            errorCode = JsonSerializer.Deserialize<AdyenErrorWire>(text, JsonOptions)?.ErrorCode;
        }
        catch (JsonException)
        {
            // An HTML or empty error page: the status alone is reported.
        }

        _logger.LogWarning("Adyen {Operation} answered HTTP {Status} {ErrorCode}", operation, (int)httpStatus, errorCode);
        return new AdyenApiException(operation, httpStatus, errorCode);
    }

    /// <summary>Reads a success body into a wire record.</summary>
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
            return JsonSerializer.Deserialize<T>(text, JsonOptions)
                ?? throw new AdyenApiException(operation, null, null);
        }
        catch (JsonException ex)
        {
            throw new AdyenApiException(operation, null, null, ex);
        }
    }
}
