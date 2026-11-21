namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// Cuts free text to the length Adyen accepts for a field, so a long value never makes Adyen refuse a request.
/// </summary>
internal static class AdyenText
{
    /// <summary>
    /// Cuts a text to at most a number of characters.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">The most characters the field takes.</param>
    /// <returns>
    /// The text itself when it fits; otherwise its first characters, without the first half of a surrogate pair that the
    /// cut would leave broken.
    /// </returns>
    public static string Truncate(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        var cut = text[..maxLength];
        return char.IsHighSurrogate(cut[^1]) ? cut[..^1] : cut;
    }
}
