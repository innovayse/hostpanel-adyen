namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The live URL prefix of a merchant account, the first part of the live Checkout host name. It is typed in by an
/// administrator and becomes part of a host name the API key is sent to, so it must not be able to change which host
/// that is.
/// </summary>
internal static class AdyenUrlPrefixes
{
    /// <summary>
    /// The most characters a prefix may have, which keeps the whole host label inside the 63 characters a label may
    /// hold.
    /// </summary>
    private const int MaxLength = 40;

    /// <summary>
    /// Tells whether a text is a live URL prefix: letters, digits and hyphens, not starting or ending with a hyphen.
    /// </summary>
    /// <param name="prefix">The prefix; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it can be placed in front of the live host name as it is.</returns>
    public static bool IsValid(string? prefix)
    {
        return prefix is { Length: > 0 and <= MaxLength }
            && prefix.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            && prefix[0] != '-'
            && prefix[^1] != '-';
    }
}
