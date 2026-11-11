using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;

/// <summary>
/// A call to Adyen failed: Adyen refused it, answered with something unusable, or did not answer. The message names the
/// operation, the failure kind, the HTTP status and Adyen's error code, and nothing else: no response message, no
/// credential and no payer data.
/// </summary>
internal sealed class AdyenApiException : Exception
{
    /// <summary>
    /// Initializes the exception.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">
    /// The HTTP status, or <see langword="null"/> when the failure produced none (a timeout, a broken connection or an
    /// answer that could not be used).
    /// </param>
    /// <param name="errorCode">Adyen's error code, or <see langword="null"/> when it gave none.</param>
    /// <param name="innerException">The exception that caused the failure, if any.</param>
    public AdyenApiException(
        AdyenOperation operation,
        AdyenFailureKind kind,
        HttpStatusCode? httpStatus = null,
        string? errorCode = null,
        Exception? innerException = null)
        : base(BuildMessage(operation, kind, httpStatus, errorCode), innerException)
    {
        Kind = kind;
        HttpStatus = httpStatus;
        ErrorCode = errorCode;
    }

    /// <summary>
    /// Gets why the call failed.
    /// </summary>
    public AdyenFailureKind Kind { get; }

    /// <summary>
    /// Gets the HTTP status, or <see langword="null"/> when there was none.
    /// </summary>
    public HttpStatusCode? HttpStatus { get; }

    /// <summary>
    /// Gets Adyen's error code, or <see langword="null"/>.
    /// </summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// Builds the message from the parts that are safe to show.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/>.</param>
    /// <param name="errorCode">Adyen's error code, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    private static string BuildMessage(
        AdyenOperation operation, AdyenFailureKind kind, HttpStatusCode? httpStatus, string? errorCode)
    {
        var status = httpStatus is { } code ? $", HTTP {(int)code}" : string.Empty;
        var detail = string.IsNullOrEmpty(errorCode) ? string.Empty : $", error code {errorCode}";
        return $"Adyen {operation} failed: {kind}{status}{detail}.";
    }
}
