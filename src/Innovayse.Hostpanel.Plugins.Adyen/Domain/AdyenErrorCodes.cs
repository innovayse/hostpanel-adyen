namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The one place the error code of a failed Adyen call is checked before it is logged, put in an exception message or
/// handed to the host. Adyen's codes are short tokens such as <c>905</c>; the body they come from is untrusted and may
/// be as large as the plugin reads, so a code is kept only when it is short and made of plain token characters.
/// </summary>
internal static class AdyenErrorCodes
{
    /// <summary>
    /// The most characters a kept error code has. Adyen's codes are a few characters; this leaves room and no more.
    /// </summary>
    public const int MaxLength = 32;

    /// <summary>
    /// Keeps an error code that is safe to show.
    /// </summary>
    /// <param name="raw">The code as Adyen's body wrote it; may be <see langword="null"/>.</param>
    /// <returns>
    /// The code when it is 1 to <see cref="MaxLength"/> characters of ASCII letters, digits, <c>-</c>, <c>_</c> and
    /// <c>.</c>; otherwise <see langword="null"/>, so the status alone is reported.
    /// </returns>
    public static string? Read(string? raw)
    {
        return raw is { Length: > 0 and <= MaxLength } && raw.All(IsTokenCharacter) ? raw : null;
    }

    /// <summary>
    /// Tells whether a character may appear in a kept error code.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for an ASCII letter or digit, a hyphen, an underscore or a dot.</returns>
    private static bool IsTokenCharacter(char character)
    {
        return character is (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '-' or '_' or '.';
    }
}
