using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;

/// <summary>
/// The setting keys of this plugin, exactly as <c>plugin.json</c> declares them.
/// </summary>
internal static class AdyenConfigKeys
{
    /// <summary>
    /// The mode, <c>test</c> or <c>live</c>.
    /// </summary>
    public const string Mode = "mode";

    /// <summary>
    /// The alphabetic ISO 4217 currency the plugin charges in.
    /// </summary>
    public const string Currency = "currency";

    /// <summary>
    /// The API key of the test environment, used in test mode; stored encrypted by the host.
    /// </summary>
    public const string TestApiKey = "test_api_key";

    /// <summary>
    /// The merchant account of the test environment.
    /// </summary>
    public const string TestMerchantAccount = "test_merchant_account";

    /// <summary>
    /// The HMAC key of the test webhook, as hexadecimal text; stored encrypted by the host.
    /// </summary>
    public const string TestHmacKey = "test_hmac_key";

    /// <summary>
    /// The API key of the live environment, used in live mode; stored encrypted by the host.
    /// </summary>
    public const string LiveApiKey = "live_api_key";

    /// <summary>
    /// The merchant account of the live environment.
    /// </summary>
    public const string LiveMerchantAccount = "live_merchant_account";

    /// <summary>
    /// The HMAC key of the live webhook, as hexadecimal text; stored encrypted by the host.
    /// </summary>
    public const string LiveHmacKey = "live_hmac_key";

    /// <summary>
    /// The live URL prefix of the merchant account, the first part of the live Checkout host name.
    /// </summary>
    public const string LiveUrlPrefix = "live_url_prefix";

    /// <summary>Key for the number of days a payment link stays open.</summary>
    public const string LinkExpiryDays = "link_expiry_days";

    /// <summary>Key for the payment method types the payment page offers and no others.</summary>
    public const string AllowedPaymentMethods = "allowed_payment_methods";

    /// <summary>Key for the payment method types the payment page never offers.</summary>
    public const string BlockedPaymentMethods = "blocked_payment_methods";

    /// <summary>
    /// The keys of the test settings.
    /// </summary>
    private static readonly AdyenModeKeys Test = new(TestApiKey, TestMerchantAccount, TestHmacKey);

    /// <summary>
    /// The keys of the live settings.
    /// </summary>
    private static readonly AdyenModeKeys Live = new(LiveApiKey, LiveMerchantAccount, LiveHmacKey);

    /// <summary>
    /// Gets the keys of the settings of one mode. This is the one place that tells the two sets apart.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The keys.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static AdyenModeKeys For(AdyenMode mode)
    {
        return mode switch
        {
            AdyenMode.Test => Test,
            AdyenMode.Live => Live,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Adyen mode."),
        };
    }
}
