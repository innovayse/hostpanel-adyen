using System.Text.Json;
using Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// Reads the JSON body of an Adyen webhook into notification items.
/// </summary>
internal sealed class AdyenNotificationReader : IAdyenNotificationReader
{
    /// <summary>
    /// How the JSON of a webhook is read: property names are given on the wire records.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <inheritdoc/>
    public IReadOnlyList<AdyenNotification>? Read(ReadOnlySpan<byte> body)
    {
        try
        {
            return JsonSerializer.Deserialize<AdyenNotificationEnvelopeWire>(body, JsonOptions)?.ToDomain();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
