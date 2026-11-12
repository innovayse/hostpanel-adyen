namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// Which Adyen environment the plugin talks to, the <c>mode</c> setting. Test and live are two separate environments
/// with their own endpoint, API key, merchant account and HMAC key. Values start at 1; 0 is not a mode.
/// </summary>
internal enum AdyenMode
{
    /// <summary>
    /// The test environment: payments are simulated and no real money moves.
    /// </summary>
    Test = 1,

    /// <summary>
    /// The live environment: payments are real and money moves.
    /// </summary>
    Live = 2,
}
