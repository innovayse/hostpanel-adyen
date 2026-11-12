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
/// failure into an <see cref="AdyenApiException"/> and never logs or reports the API key or a response body. An answer
/// is read only up to <see cref="MaxResponseBytes"/>, and only when it comes from the host that was called.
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
    /// How many bytes of an answer are read in one step.
    /// </summary>
    private const int ReadChunkBytes = 8192;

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
    /// The host of the base address, which every answer must come from.
    /// </summary>
    private readonly string _expectedHost;

    /// <summary>
    /// Structured logger; the key and bodies are never logged.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// The clock the timeout of every call runs on, so a test can drive it.
    /// </summary>
    private readonly TimeProvider _clock;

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
        _expectedHost = new Uri(_baseAddress).Host;
        _logger = logger;
        _clock = clock;
    }

    /// <inheritdoc/>
    /// <exception cref="AdyenApiException">Adyen refused the call or could not be reached.</exception>
    public async Task<AdyenPaymentLink> CreatePaymentLinkAsync(
        PaymentInstruction instruction, string reference, AdyenCurrency currency, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(
            AdyenRequests.CreatePaymentLink(instruction, reference, currency, _options.MerchantAccount));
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
    /// Reads at most <see cref="MaxResponseBytes"/> of an answer body as text. The answer arrives with its headers read
    /// only (see <see cref="SendAsync"/>), so the body is still on the wire when this starts: a body that announces
    /// more than the limit is refused without a byte of it being read, and one that does not announce its length is
    /// read in steps and abandoned as soon as it passes the limit.
    /// </summary>
    /// <param name="content">The body.</param>
    /// <param name="operation">What is being done, for the error.</param>
    /// <param name="status">The HTTP status of the answer, for the error.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body text.</returns>
    /// <exception cref="AdyenApiException">The body is longer than <see cref="MaxResponseBytes"/>.</exception>
    private static async Task<string> ReadBoundedAsync(
        HttpContent content, AdyenOperation operation, HttpStatusCode status, CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxResponseBytes)
        {
            throw new AdyenApiException(operation, AdyenFailureKind.UnreadableAnswer, status);
        }

        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[ReadChunkBytes];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(), ct)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                throw new AdyenApiException(operation, AdyenFailureKind.UnreadableAnswer, status);
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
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
        CancellationToken ct)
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

        using var timer = new CancellationTokenSource(RequestTimeout, _clock);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);
        try
        {
            // The headers only: with the default the client reads the whole body into memory before it returns, which
            // would make the limit on the body below no limit at all.
            using var response = await _http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            RequireExpectedHost(response, operation);
            var text = await ReadBoundedAsync(response.Content, operation, response.StatusCode, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, response.StatusCode, text);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Only the timeout fired: the caller did not cancel.
            _logger.LogWarning("Adyen {Operation} timed out", operation);
            throw new AdyenApiException(operation, AdyenFailureKind.Timeout);
        }
        catch (HttpRequestException ex)
        {
            throw ConnectionFailure(operation, ex);
        }
        catch (IOException ex)
        {
            // A body that broke after its headers arrived.
            throw ConnectionFailure(operation, ex);
        }
    }

    /// <summary>
    /// Builds the exception for a call that broke on the network. The cause is named in the log by type only and is not
    /// kept: its text can quote what was sent or received.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="cause">The exception the transport raised.</param>
    /// <returns>The exception.</returns>
    private AdyenApiException ConnectionFailure(AdyenOperation operation, Exception cause)
    {
        _logger.LogWarning("Adyen {Operation} could not reach Adyen: {Reason}", operation, cause.GetType().Name);
        return new AdyenApiException(operation, AdyenFailureKind.ConnectionFailed);
    }

    /// <summary>
    /// Refuses an answer that did not come from the host that was called. The HTTP client of the host follows redirects
    /// on its own, and this plugin cannot switch that off, so a redirect to another host can not be stopped before the
    /// request is repeated there. What this check guarantees is that such an answer is never read and never believed.
    /// An answer that does not report the address it came from is refused too: the client of the host always fills it
    /// in, so a missing one is not an answer this plugin can vouch for.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="operation">What is being done, for the error.</param>
    /// <exception cref="AdyenApiException">The final address of the answer is missing or on another host.</exception>
    private void RequireExpectedHost(HttpResponseMessage response, AdyenOperation operation)
    {
        var final = response.RequestMessage?.RequestUri;
        if (final is null || !IsExpectedAddress(final))
        {
            _logger.LogWarning("Adyen {Operation} was answered from a host that was not called", operation);
            throw new AdyenApiException(operation, AdyenFailureKind.RedirectedAway, response.StatusCode);
        }
    }

    /// <summary>
    /// Tells whether an address is an https address on the host that was called.
    /// </summary>
    /// <param name="address">The address an answer says it came from.</param>
    /// <returns><see langword="true"/> for an https address on the expected host.</returns>
    private bool IsExpectedAddress(Uri address)
    {
        return address.Scheme == Uri.UriSchemeHttps
            && string.Equals(address.Host, _expectedHost, StringComparison.OrdinalIgnoreCase);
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
