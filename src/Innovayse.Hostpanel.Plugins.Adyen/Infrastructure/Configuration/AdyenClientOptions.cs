using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;

/// <summary>
/// What the API client needs to talk to one Adyen environment. It is a class and not a record on purpose: a record
/// prints every member, and the API key must never reach a log line or a message. Building it checks the shape of the
/// key and of the live URL prefix, so a client can only be given an endpoint and a key that can be sent as they are.
/// </summary>
internal sealed class AdyenClientOptions
{
    /// <summary>
    /// Initializes the options.
    /// </summary>
    /// <param name="mode">The environment the options are for.</param>
    /// <param name="apiKey">The API key of that environment; never written to a log or a message.</param>
    /// <param name="merchantAccount">The merchant account of that environment.</param>
    /// <param name="liveUrlPrefix">The live URL prefix of the merchant account; read only in live mode.</param>
    /// <exception cref="ArgumentException"><paramref name="merchantAccount"/> is empty or white space.</exception>
    /// <exception cref="AdyenRefusalException">
    /// The API key holds characters an API key never has, or the mode is live and the prefix is not a valid live URL
    /// prefix.
    /// </exception>
    public AdyenClientOptions(AdyenMode mode, string apiKey, string merchantAccount, string? liveUrlPrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(merchantAccount);
        if (!AdyenApiKeys.IsWellFormed(apiKey))
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.SettingInvalid,
                $"Adyen: the '{AdyenConfigKeys.For(mode).ApiKey}' setting holds characters an API key never has.");
        }

        if (mode == AdyenMode.Live && !AdyenUrlPrefixes.IsValid(liveUrlPrefix))
        {
            throw new AdyenRefusalException(
                AdyenFailureKind.SettingInvalid,
                $"Adyen: the '{AdyenConfigKeys.LiveUrlPrefix}' setting must be the live URL prefix of the merchant "
                + "account, made of letters, digits and hyphens.");
        }

        Mode = mode;
        ApiKey = apiKey;
        MerchantAccount = merchantAccount;
        LiveUrlPrefix = mode == AdyenMode.Live ? liveUrlPrefix : null;
    }

    /// <summary>
    /// Gets the environment the options are for.
    /// </summary>
    public AdyenMode Mode { get; }

    /// <summary>
    /// Gets the API key every call is authorised with; never written to a log or a message.
    /// </summary>
    public string ApiKey { get; }

    /// <summary>
    /// Gets the merchant account every payment link and refund is made for.
    /// </summary>
    public string MerchantAccount { get; }

    /// <summary>
    /// Gets the live URL prefix, or <see langword="null"/> in test mode.
    /// </summary>
    public string? LiveUrlPrefix { get; }
}
