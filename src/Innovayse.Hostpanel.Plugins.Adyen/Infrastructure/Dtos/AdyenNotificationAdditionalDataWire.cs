using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// The additional data of a notification item. Adyen adds many members; the signature is the only one this plugin
/// reads.
/// </summary>
/// <param name="HmacSignature">The base64 HMAC signature of the item.</param>
internal sealed record AdyenNotificationAdditionalDataWire(
    [property: JsonPropertyName("hmacSignature")] string? HmacSignature);
