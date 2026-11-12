using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;

/// <summary>
/// A call to Adyen failed: Adyen refused it, answered with something unusable, or did not answer. The message names the
/// operation, the failure kind, the HTTP status and Adyen's error code, and nothing else: no response message, no
/// credential and no payer data. It never carries an inner exception either: the text of a transport or parser failure
/// can repeat what was sent or received, so the cause is logged by type only and dropped.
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
    public AdyenApiException(
        AdyenOperation operation,
        AdyenFailureKind kind,
        HttpStatusCode? httpStatus = null,
        string? errorCode = null)
        : base(BuildMessage(operation, kind, httpStatus, errorCode))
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
