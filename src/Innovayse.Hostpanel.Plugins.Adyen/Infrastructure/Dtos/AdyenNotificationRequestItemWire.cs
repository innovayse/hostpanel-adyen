using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// One notification item as Adyen writes it inside <c>NotificationRequestItem</c>.
/// </summary>
/// <param name="AdditionalData">The additional data, which carries the signature.</param>
/// <param name="Amount">The amount of the event.</param>
/// <param name="EventCode">The event code word, for example <c>AUTHORISATION</c>.</param>
/// <param name="MerchantAccountCode">The merchant account the event belongs to.</param>
/// <param name="MerchantReference">The merchant reference of the payment.</param>
/// <param name="OriginalReference">The reference of the payment the event modifies.</param>
/// <param name="PspReference">Adyen's reference of the event.</param>
/// <param name="Success">
/// Whether the event succeeded, written as the text <c>true</c> or <c>false</c> (a JSON boolean is read too).
/// </param>
internal sealed record AdyenNotificationRequestItemWire(
    [property: JsonPropertyName("additionalData")] AdyenNotificationAdditionalDataWire? AdditionalData,
    [property: JsonPropertyName("amount")] AdyenAmountWire? Amount,
    [property: JsonPropertyName("eventCode")] string? EventCode,
    [property: JsonPropertyName("merchantAccountCode")] string? MerchantAccountCode,
    [property: JsonPropertyName("merchantReference")] string? MerchantReference,
    [property: JsonPropertyName("originalReference")] string? OriginalReference,
    [property: JsonPropertyName("pspReference")] string? PspReference,
    [property: JsonPropertyName("success")] JsonElement? Success)
{
    /// <summary>
    /// Converts the wire item into the plugin's own notification.
    /// </summary>
    /// <param name="live">Whether the envelope that held the item says it is a live notification.</param>
    /// <returns>The notification.</returns>
    public AdyenNotification ToDomain(bool? live)
    {
        return new AdyenNotification(
            live,
            PspReference,
            OriginalReference,
            MerchantAccountCode,
            MerchantReference,
            Amount?.ValueText(),
            Amount?.Currency,
            EventCode,
            AdyenJsonFlags.Read(Success),
            AdditionalData?.HmacSignature);
    }
}
