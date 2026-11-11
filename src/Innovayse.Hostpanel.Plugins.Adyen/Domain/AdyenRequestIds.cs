namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// Builds the idempotency keys Adyen deduplicates a create-link or refund call by. Adyen accepts a key of at most 64
/// characters, which is exactly the length of a SHA-256 digest in hexadecimal, so a key is the digest alone.
/// </summary>
internal static class AdyenRequestIds
{
    /// <summary>
    /// The scope of the key of a create-link call, hashed in so a link key never equals a refund key.
    /// </summary>
    private const string PaymentLinkScope = "paymentlink";

    /// <summary>
    /// The scope of the key of a refund call.
    /// </summary>
    private const string RefundScope = "refund";

    /// <summary>
    /// The separator between the scope and the text; the scopes are fixed words, so two different pairs never hash
    /// alike.
    /// </summary>
    private const char ScopeSeparator = '\n';

    /// <summary>
    /// Builds the key for creating a payment link from the exact request body, which holds everything that defines the
    /// link. The same request repeated after a timeout returns the first link, while a request with a changed amount,
    /// reference or return address is a new key and never gets an earlier link back. The full digest is used and
    /// nothing is cut off.
    /// </summary>
    /// <param name="requestBody">The JSON body of the create call.</param>
    /// <returns>The key.</returns>
    public static string ForPaymentLink(string requestBody)
    {
        return Digest(PaymentLinkScope, requestBody);
    }

    /// <summary>
    /// Builds a key for one refund. It is new on every call: two refunds of the same amount are both legitimate.
    /// </summary>
    /// <returns>The key.</returns>
    public static string ForRefund()
    {
        return Digest(RefundScope, Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// Builds the key for a refund from the host's stable refund id. The host reuses the id on every retry of one
    /// refund and gives another refund another id, so a retry returns the first refund instead of making a second one.
    /// The id is digested whole, never cut, so two ids that share a beginning stay two operations.
    /// </summary>
    /// <param name="refundId">The host's refund id, opaque ASCII of at most 64 characters.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
    public static string ForRefund(string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);
        return Digest(RefundScope, refundId);
    }

    /// <summary>
    /// Hashes a scope and a text together.
    /// </summary>
    /// <param name="scope">The scope word.</param>
    /// <param name="text">The text.</param>
    /// <returns>The 64 character digest.</returns>
    private static string Digest(string scope, string text)
    {
        return AdyenDigests.Sha256Hex(scope + ScopeSeparator + text);
    }
}
