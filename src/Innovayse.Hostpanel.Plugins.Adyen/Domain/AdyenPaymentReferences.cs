namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The merchant reference format of this plugin and the keys under which the plugin keeps the payment reference Adyen
/// reports for a payment. A reference made by the plugin starts with <see cref="Prefix"/>, which is how the webhook
/// tells the payments of this plugin from any other payment on the same merchant account and records only the former,
/// so the plugin's store holds one entry per payment of its own and nothing else.
/// </summary>
internal static class AdyenPaymentReferences
{
    /// <summary>
    /// The start of every merchant reference the plugin creates.
    /// </summary>
    public const string Prefix = "hostpanel-";

    /// <summary>
    /// The most characters Adyen accepts in the merchant reference of a payment link.
    /// </summary>
    public const int MaxReferenceLength = 80;

    /// <summary>
    /// The prefix of every store key, which keeps this plugin's keys apart from any other use of its store.
    /// </summary>
    private const string KeyPrefix = "adyen:psp:";

    /// <summary>
    /// How many hexadecimal digits of the digest a store key keeps: 128 bits, far more than the few hundred keys the
    /// store holds need, and short enough for the index of the keys to stay small.
    /// </summary>
    public const int DigestLength = 32;

    /// <summary>
    /// Gets the longest order number the plugin can turn into a merchant reference: Adyen's limit less the prefix.
    /// </summary>
    public static int MaxOrderNumberLength => MaxReferenceLength - Prefix.Length;

    /// <summary>
    /// Builds the merchant reference of the payment of an order.
    /// </summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <returns>The merchant reference: the prefix and the order number.</returns>
    /// <exception cref="ArgumentException">
    /// The order number is empty or longer than <see cref="MaxOrderNumberLength"/>.
    /// </exception>
    public static string ForOrder(string orderNumber)
    {
        if (string.IsNullOrWhiteSpace(orderNumber) || orderNumber.Length > MaxOrderNumberLength)
        {
            throw new ArgumentException(
                $"The order number must be 1 to {MaxOrderNumberLength} characters.", nameof(orderNumber));
        }

        return Prefix + orderNumber;
    }

    /// <summary>
    /// Tells whether a merchant reference is one this plugin created.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of a notification; may be <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> for the prefix followed by at least one more character, within Adyen's limit.
    /// </returns>
    public static bool IsOwn(string? merchantReference)
    {
        return merchantReference is { Length: > 0 and <= MaxReferenceLength }
            && merchantReference.StartsWith(Prefix, StringComparison.Ordinal)
            && merchantReference.Length > Prefix.Length;
    }

    /// <summary>
    /// Builds the digest that names the store entry of a merchant reference.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of the payment link.</param>
    /// <returns>Lower case hexadecimal, <see cref="DigestLength"/> characters.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="merchantReference"/> is null, empty or white space.
    /// </exception>
    public static string DigestOf(string merchantReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(merchantReference);
        return AdyenDigests.Sha256Hex(merchantReference)[..DigestLength];
    }

    /// <summary>
    /// Tells whether a text is a digest made by <see cref="DigestOf"/>.
    /// </summary>
    /// <param name="text">The text, for example a part of a line of the index.</param>
    /// <returns><see langword="true"/> for exactly <see cref="DigestLength"/> lower case hexadecimal digits.</returns>
    public static bool IsDigest(string text)
    {
        return text.Length == DigestLength
            && text.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }

    /// <summary>
    /// Builds the store key of the payment that was created with a merchant reference.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of the payment link.</param>
    /// <returns>The key: letters, digits and colons only, well inside the store's 200 characters.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="merchantReference"/> is null, empty or white space.
    /// </exception>
    public static string KeyFor(string merchantReference)
    {
        return KeyPrefix + DigestOf(merchantReference);
    }

    /// <summary>
    /// Builds the store key that a digest from the index of recorded payments names.
    /// </summary>
    /// <param name="digest">A digest made by <see cref="DigestOf"/>.</param>
    /// <returns>The key.</returns>
    public static string KeyOfDigest(string digest)
    {
        return KeyPrefix + digest;
    }
}
