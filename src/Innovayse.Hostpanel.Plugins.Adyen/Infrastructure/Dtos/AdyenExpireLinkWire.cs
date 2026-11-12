using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// The body that expires a payment link.
/// </summary>
/// <param name="Status">The new status word of the link.</param>
internal sealed record AdyenExpireLinkWire([property: JsonPropertyName("status")] string Status);
