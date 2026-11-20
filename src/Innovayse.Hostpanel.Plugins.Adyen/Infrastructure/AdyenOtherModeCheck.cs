using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// Guards against the one setup mistake the two environments allow: a payment made in one mode and looked up in the
/// other. A link Adyen does not know under the current mode is looked up in the other mode too, and a key given to both
/// modes is refused, since Adyen keys carry no marker of their environment.
/// </summary>
internal sealed class AdyenOtherModeCheck
{
    /// <summary>Reads a setting by key; <see langword="null"/> for one that is not set.</summary>
    private readonly Func<string, string?> _setting;

    /// <summary>Builds the client of a mode; it throws when the settings of the mode are missing or unusable.</summary>
    private readonly Func<AdyenMode, IAdyenApi> _createClient;

    /// <summary>Initializes a new instance of the <see cref="AdyenOtherModeCheck"/> class.</summary>
    /// <param name="setting">Reads a setting by key; <see langword="null"/> for one that is not set.</param>
    /// <param name="createClient">Builds the client of a mode.</param>
    public AdyenOtherModeCheck(Func<string, string?> setting, Func<AdyenMode, IAdyenApi> createClient)
    {
        _setting = setting;
        _createClient = createClient;
    }

    /// <summary>
    /// Called when Adyen does not know a link under the environment of the current mode. If the other mode is set up
    /// and Adyen knows the link there, the payment was made in the other mode, which is a setup mistake the
    /// administrator must see, not a payment that never completed. If the other mode is not set up there is nothing to
    /// look in, so the missing link stays a missing link. Only a missing link under the other environment counts as
    /// "not there"; any other answer (a refused key, a rate limit, an outage, a timeout) is raised, since the question
    /// was not answered.
    /// </summary>
    /// <param name="mode">The mode the plugin is set to.</param>
    /// <param name="linkId">The payment link id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the check is done.</returns>
    /// <exception cref="AdyenRefusalException">The link exists in the other environment.</exception>
    /// <exception cref="AdyenApiException">
    /// Adyen refused the look in the other environment for a reason other than a missing link, or could not be reached.
    /// </exception>
    public async Task ThrowWhenInTheOtherModeAsync(AdyenMode mode, string linkId, CancellationToken ct)
    {
        var other = AdyenModes.Opposite(mode);
        if (!IsSetUp(other))
        {
            return;
        }

        try
        {
            await _createClient(other).GetPaymentLinkAsync(linkId, ct);
        }
        catch (AdyenApiException ex) when (ex.HttpStatus == HttpStatusCode.NotFound)
        {
            return;
        }

        throw new AdyenRefusalException(
            AdyenFailureKind.OtherModeHasPayment,
            $"Adyen: the payment link exists in {AdyenModes.NameOf(other)} mode, but the plugin is set to "
            + $"{AdyenModes.NameOf(mode)} mode. Set the '{AdyenConfigKeys.Mode}' setting to match the payment.");
    }

    /// <summary>Tells whether the other mode holds the same API key as a mode.</summary>
    /// <param name="mode">The mode whose key is given.</param>
    /// <param name="apiKey">The API key of that mode; never written to a log or a message.</param>
    /// <returns><see langword="true"/> when the other mode's key is the same.</returns>
    public bool SharesTheKeyWithTheOtherMode(AdyenMode mode, string apiKey)
    {
        var other = _setting(AdyenConfigKeys.For(AdyenModes.Opposite(mode)).ApiKey);
        return string.Equals(other, apiKey, StringComparison.Ordinal);
    }

    /// <summary>
    /// Tells whether a mode has everything a client needs: a key that can be sent, a merchant account and, for live, a
    /// valid URL prefix. It reads the settings and refuses nothing, so a look in the other mode never turns a setting
    /// that is missing there into an error here.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns><see langword="true"/> when a client can be built for the mode.</returns>
    private bool IsSetUp(AdyenMode mode)
    {
        var keys = AdyenConfigKeys.For(mode);
        var apiKey = _setting(keys.ApiKey);
        return apiKey is not null
            && AdyenApiKeys.IsWellFormed(apiKey)
            && _setting(keys.MerchantAccount) is not null
            && (mode == AdyenMode.Test || AdyenUrlPrefixes.IsValid(_setting(AdyenConfigKeys.LiveUrlPrefix)))
            && !SharesTheKeyWithTheOtherMode(mode, apiKey);
    }
}
