using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The one place a text is turned into a fixed length hexadecimal digest, so a key built from it is always safe to send
/// or store.
/// </summary>
internal static class AdyenDigests
{
    /// <summary>
    /// Hashes a text to lower-case hexadecimal.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The 64 character SHA-256 digest.</returns>
    public static string Sha256Hex(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
