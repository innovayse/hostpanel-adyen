namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// One currency this plugin charges in.
/// </summary>
/// <param name="Alpha">The alphabetic ISO 4217 code Adyen uses, for example <c>EUR</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>978</c>.</param>
internal sealed record AdyenCurrency(string Alpha, string Numeric);
