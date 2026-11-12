using System.Text.Json;
using Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// Reads the JSON body of an Adyen webhook into notification items. A member is read only under the exact name, in the
/// exact case, its wire record pins (the names Adyen's documentation shows), like every answer of the API client: a
/// member in another case is not read.
/// </summary>
internal sealed class AdyenNotificationReader : IAdyenNotificationReader
{
    /// <inheritdoc/>
    public IReadOnlyList<AdyenNotification>? Read(ReadOnlySpan<byte> body)
    {
        try
        {
            return JsonSerializer.Deserialize<AdyenNotificationEnvelopeWire>(body)?.ToDomain();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
