using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;

/// <summary>
/// Reads the body of an Adyen webhook. The application layer depends on this port, never on the JSON reader behind it.
/// </summary>
internal interface IAdyenNotificationReader
{
    /// <summary>
    /// Reads the notification items of a webhook body.
    /// </summary>
    /// <param name="body">The raw request body.</param>
    /// <returns>
    /// The items in the order they came, or <see langword="null"/> when the body is not a notification the plugin can
    /// read.
    /// </returns>
    IReadOnlyList<AdyenNotification>? Read(ReadOnlySpan<byte> body);
}
