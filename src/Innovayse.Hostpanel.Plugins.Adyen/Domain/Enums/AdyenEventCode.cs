namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// The kind of event a webhook notification reports (<c>AUTHORISATION</c> and so on). Read with
/// <see cref="AdyenWire.ReadEventCode"/>. Values start at 1.
/// </summary>
internal enum AdyenEventCode
{
    /// <summary>
    /// An event this plugin does not act on.
    /// </summary>
    Unknown = 1,

    /// <summary>
    /// A payment was authorised or refused; with a successful outcome it names the payment reference a refund needs.
    /// </summary>
    Authorisation = 2,
}
