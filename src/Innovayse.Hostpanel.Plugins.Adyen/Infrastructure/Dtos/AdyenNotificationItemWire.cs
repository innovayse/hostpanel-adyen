using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// One entry of the <c>notificationItems</c> list, which wraps the item itself.
/// </summary>
/// <param name="NotificationRequestItem">The notification item.</param>
internal sealed record AdyenNotificationItemWire(
    [property: JsonPropertyName("NotificationRequestItem")] AdyenNotificationRequestItemWire? NotificationRequestItem);
