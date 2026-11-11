namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The shape of an Adyen API key. A key carries no marker of the environment it belongs to, so the plugin keeps one key
/// per environment in separate settings and checks here only that a key is something that can be sent as a header
/// value.
/// </summary>
internal static class AdyenApiKeys
{
    /// <summary>
    /// Tells whether a key can be sent as a header value: not empty, and printable ASCII only, with no space, no
    /// control character and no line break. A key that fails is refused before any call, and its text is never put in a
    /// message.
    /// </summary>
    /// <param name="key">The API key; never written to a log or a message.</param>
    /// <returns><see langword="true"/> when the key can be sent as it is.</returns>
    public static bool IsWellFormed(string key)
    {
        return key.Length > 0 && key.All(c => c is > ' ' and < '\u007f');
    }
}
