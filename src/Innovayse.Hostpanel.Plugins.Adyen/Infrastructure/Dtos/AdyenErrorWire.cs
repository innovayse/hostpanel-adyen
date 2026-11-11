using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// The error body of a failed call. Adyen also writes a free-text <c>message</c>; it is deliberately not read, because it can
/// repeat what was sent.
/// </summary>
/// <param name="ErrorCode">Adyen's error code, for example <c>905</c>.</param>
internal sealed record AdyenErrorWire([property: JsonPropertyName("errorCode")] string? ErrorCode);
