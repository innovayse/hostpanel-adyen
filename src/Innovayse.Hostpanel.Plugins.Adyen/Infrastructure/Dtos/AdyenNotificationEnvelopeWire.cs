using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// The body of a standard webhook: the live flag and the list of notification items.
/// </summary>
/// <param name="Live">
/// Whether the notifications are live ones, written as the text <c>true</c> or <c>false</c> (a JSON boolean is read
/// too).
/// </param>
/// <param name="NotificationItems">The notification items.</param>
internal sealed record AdyenNotificationEnvelopeWire(
    [property: JsonPropertyName("live")] JsonElement? Live,
    [property: JsonPropertyName("notificationItems")] IReadOnlyList<AdyenNotificationItemWire?>? NotificationItems)
{
    /// <summary>
    /// Converts the wire envelope into the plugin's own notifications.
    /// </summary>
    /// <returns>
    /// The notifications in the order they came, or <see langword="null"/> when the list is missing or holds an entry
    /// without an item.
    /// </returns>
    public IReadOnlyList<AdyenNotification>? ToDomain()
    {
        if (NotificationItems is null)
        {
            return null;
        }

        var live = AdyenJsonFlags.Read(Live);
        var notifications = new List<AdyenNotification>();
        foreach (var entry in NotificationItems)
        {
            if (entry?.NotificationRequestItem is not { } item)
            {
                return null;
            }

            notifications.Add(item.ToDomain(live));
        }

        return notifications;
    }
}
