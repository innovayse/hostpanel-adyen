namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;

/// <summary>
/// The setting keys that belong to one environment. They are names of settings, never the values.
/// </summary>
/// <param name="ApiKey">The key of the setting that holds the API key.</param>
/// <param name="MerchantAccount">The key of the setting that holds the merchant account.</param>
/// <param name="HmacKey">The key of the setting that holds the webhook HMAC key.</param>
internal sealed record AdyenModeKeys(string ApiKey, string MerchantAccount, string HmacKey);
