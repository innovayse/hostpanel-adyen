namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// A refund request as Adyen answers it, free of any wire format.
/// </summary>
/// <param name="Id">Adyen's reference of the refund request; the reference this plugin hands back to the host.</param>
/// <param name="PaymentId">
/// The payment reference the refund was made against, as Adyen echoes it, or <see langword="null"/> when missing.
/// </param>
/// <param name="Status">The status word exactly as Adyen wrote it, for example <c>received</c>.</param>
internal sealed record AdyenRefund(string? Id, string? PaymentId, string? Status);
