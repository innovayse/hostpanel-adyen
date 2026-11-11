using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;

/// <summary>
/// A call to Adyen failed: Adyen refused it, answered with something unreadable, or did not answer. The message names the
/// operation, the HTTP status and Adyen's error code, and nothing else: no response message, no credential and no payer data.
/// </summary>
internal sealed class AdyenApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/> when the failure produced none (a timeout, a broken connection or an answer that could not be used).</param>
    /// <param name="errorCode">Adyen's error code, or <see langword="null"/> when it gave none.</param>
    /// <param name="innerException">The exception that caused the failure, if any.</param>
    public AdyenApiException(AdyenOperation operation, HttpStatusCode? httpStatus, string? errorCode, Exception? innerException = null)
        : base(BuildMessage(operation, httpStatus, errorCode), innerException)
    {
        HttpStatus = httpStatus;
        ErrorCode = errorCode;
    }

    /// <summary>Gets the HTTP status, or <see langword="null"/> when there was none.</summary>
    public HttpStatusCode? HttpStatus { get; }

    /// <summary>Gets Adyen's error code, or <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Builds the message from the parts that are safe to show.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/>.</param>
    /// <param name="errorCode">Adyen's error code, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    private static string BuildMessage(AdyenOperation operation, HttpStatusCode? httpStatus, string? errorCode)
    {
        var status = httpStatus is { } code ? $"HTTP {(int)code}" : "no usable response";
        var detail = string.IsNullOrEmpty(errorCode) ? string.Empty : $" (error code {errorCode})";
        return $"Adyen {operation} failed: {status}{detail}.";
    }
}
