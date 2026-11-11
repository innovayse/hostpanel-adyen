namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The keys under which the plugin keeps the payment reference Adyen reports for a payment. A refund is made against that
/// reference, and the Checkout API does not return it when a payment link is read, so the webhook records it and a refund
/// reads it back. The key is made from the digest of the merchant reference, so any order number is a valid store key.
/// </summary>
internal static class AdyenPaymentReferences
{
    /// <summary>The prefix of every key, which keeps this plugin's keys apart from any other use of its store.</summary>
    private const string KeyPrefix = "adyen:psp:";

    /// <summary>Builds the store key of the payment that was created with a merchant reference.</summary>
    /// <param name="merchantReference">The merchant reference of the payment link, the order number of the host.</param>
    /// <returns>The key: letters, digits and colons only, well inside the store's 200 characters.</returns>
    /// <exception cref="ArgumentException"><paramref name="merchantReference"/> is null, empty or white space.</exception>
    public static string KeyFor(string merchantReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(merchantReference);
        return KeyPrefix + AdyenDigests.Sha256Hex(merchantReference);
    }
}
