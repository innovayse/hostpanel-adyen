using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The HMAC signature Adyen puts on every webhook notification item. It is computed with SHA-256 over the item's
/// <c>pspReference</c>, <c>originalReference</c>, <c>merchantAccountCode</c>, <c>merchantReference</c>, amount value,
/// amount currency, <c>eventCode</c> and <c>success</c>, joined with colons (a backslash or colon inside a field is
/// escaped with a backslash), using the hexadecimal HMAC key of the webhook as the key, and is sent base64 encoded.
/// </summary>
internal static class AdyenWebhookSignature
{
    /// <summary>
    /// The separator between the signed fields.
    /// </summary>
    private const char FieldSeparator = ':';

    /// <summary>
    /// The character that escapes a separator or itself inside a field.
    /// </summary>
    private const char EscapeCharacter = '\\';

    /// <summary>
    /// The text of a successful outcome in the signed data.
    /// </summary>
    private const string TrueText = "true";

    /// <summary>
    /// The text of an unsuccessful outcome in the signed data.
    /// </summary>
    private const string FalseText = "false";

    /// <summary>
    /// Tells whether an HMAC key is usable: not empty, an even number of hexadecimal digits and nothing else.
    /// </summary>
    /// <param name="hexKey">The HMAC key as the Customer Area shows it; never written to a log or a message.</param>
    /// <returns><see langword="true"/> when the key can be turned into bytes.</returns>
    public static bool IsWellFormedKey(string? hexKey)
    {
        return hexKey is { Length: > 0 } && hexKey.Length % 2 == 0 && hexKey.All(Uri.IsHexDigit);
    }

    /// <summary>
    /// Tells whether an item carries the signature the HMAC key produces, compared in constant time.
    /// </summary>
    /// <param name="item">The notification item.</param>
    /// <param name="hexKey">The HMAC key; never written to a log or a message.</param>
    /// <returns>
    /// <see langword="false"/> when the key is unusable, the item has no signature or the signature differs.
    /// </returns>
    public static bool IsValid(AdyenNotification item, string hexKey)
    {
        if (!IsWellFormedKey(hexKey) || string.IsNullOrEmpty(item.Signature))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Compute(item, hexKey)),
            Encoding.UTF8.GetBytes(item.Signature));
    }

    /// <summary>
    /// Computes the signature of an item.
    /// </summary>
    /// <param name="item">The notification item.</param>
    /// <param name="hexKey">The HMAC key; it must be well formed.</param>
    /// <returns>The base64 signature.</returns>
    /// <exception cref="FormatException"><paramref name="hexKey"/> is not well formed.</exception>
    private static string Compute(AdyenNotification item, string hexKey)
    {
        var signed = string.Join(
            FieldSeparator,
            Escape(item.PspReference),
            Escape(item.OriginalReference),
            Escape(item.MerchantAccountCode),
            Escape(item.MerchantReference),
            Escape(item.AmountValue),
            Escape(item.AmountCurrency),
            Escape(item.EventCode),
            item.Success is { } success ? (success ? TrueText : FalseText) : string.Empty);
        var key = Convert.FromHexString(hexKey);
        return Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(signed)));
    }

    /// <summary>
    /// Escapes a field for the signed data.
    /// </summary>
    /// <param name="field">The field; a missing one counts as empty.</param>
    /// <returns>The field with every backslash and colon escaped.</returns>
    private static string Escape(string? field)
    {
        return (field ?? string.Empty)
            .Replace(EscapeCharacter.ToString(), EscapeCharacter.ToString() + EscapeCharacter)
            .Replace(FieldSeparator.ToString(), EscapeCharacter.ToString() + FieldSeparator);
    }
}
