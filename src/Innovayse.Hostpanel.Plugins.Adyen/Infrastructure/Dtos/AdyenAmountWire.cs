using System.Text.Json;
using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

/// <summary>
/// An amount as Adyen writes it: an alphabetic currency and the value as a whole number of minor units.
/// </summary>
/// <param name="Currency">The alphabetic ISO 4217 currency code, for example <c>EUR</c>.</param>
/// <param name="Value">
/// The amount in minor units, kept as the JSON value that came so a fraction or an out of range number is seen as such
/// and never rounded or cut by the reader.
/// </param>
internal sealed record AdyenAmountWire(
    [property: JsonPropertyName("currency")] string? Currency,
    [property: JsonPropertyName("value")] JsonElement? Value)
{
    /// <summary>
    /// Builds the amount of a request.
    /// </summary>
    /// <param name="currency">The alphabetic ISO 4217 currency code.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The amount, written as a whole number.</returns>
    public static AdyenAmountWire Of(string currency, long amountMinor)
    {
        return new AdyenAmountWire(currency, JsonSerializer.SerializeToElement(amountMinor));
    }

    /// <summary>
    /// Reads the value as minor units, exactly.
    /// </summary>
    /// <returns>
    /// The amount, or <see langword="null"/> when the value is missing, is not a JSON number, is not a whole number
    /// that fits a <see langword="long"/> (a fraction, an exponent form or a larger number), or is not above zero.
    /// </returns>
    public long? ToMinor()
    {
        return Value is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var minor) && minor > 0
            ? minor
            : null;
    }

    /// <summary>
    /// Reads the value as the text Adyen wrote, which a webhook signature is computed over.
    /// </summary>
    /// <returns>
    /// The number as written, or <see langword="null"/> when the value is missing or is not a JSON number.
    /// </returns>
    public string? ValueText()
    {
        return Value is { ValueKind: JsonValueKind.Number } number ? number.GetRawText() : null;
    }
}
