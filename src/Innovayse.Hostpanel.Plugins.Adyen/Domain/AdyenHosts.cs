namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// Recognises addresses that belong to Adyen, so a plugin never redirects a payer to a foreign one.
/// </summary>
internal static class AdyenHosts
{
    /// <summary>
    /// The registrable domains a payment link address lives under.
    /// </summary>
    private static readonly string[] Domains = ["adyen.link", "adyen.com"];

    /// <summary>
    /// Tells whether an address is an <c>https</c> URL on one of Adyen's domains or a subdomain of one.
    /// </summary>
    /// <param name="url">The address to check; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is an Adyen https address.</returns>
    public static bool IsAdyenHttpsUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && Domains.Any(domain => uri.Host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
    }
}
