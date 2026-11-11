using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// Reads the true or false flags of Adyen's JSON, which it writes as text.
/// </summary>
internal static class AdyenJsonFlags
{
    /// <summary>
    /// Reads a flag written as a JSON boolean or as the text <c>true</c> or <c>false</c>.
    /// </summary>
    /// <param name="element">The JSON value; may be <see langword="null"/> when the member is missing.</param>
    /// <returns>The flag, or <see langword="null"/> when the value is missing or is anything else.</returns>
    public static bool? Read(JsonElement? element)
    {
        if (element is not { } value)
        {
            return null;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.String:
                return bool.TryParse(value.GetString(), out var parsed) ? parsed : null;
            default:
                return null;
        }
    }
}
