using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.Adyen.Infrastructure;

/// <summary>
/// The Adyen Checkout API endpoints this plugin calls, for the test and the live environment.
/// </summary>
internal static class AdyenEndpoints
{
    /// <summary>
    /// The payment links collection: create a payment link.
    /// </summary>
    public const string PaymentLinks = "/paymentLinks";

    /// <summary>The path that answers with the API credential the key belongs to.</summary>
    public const string Me = "/me";

    /// <summary>The base address of the Management API in the test environment.</summary>
    private const string TestManagementBaseAddress = "https://management-test.adyen.com/v3";

    /// <summary>The base address of the Management API in the live environment; it does not depend on the merchant's URL prefix.</summary>
    private const string LiveManagementBaseAddress = "https://management-live.adyen.com/v3";

    /// <summary>
    /// The version of the Checkout API this plugin is written against.
    /// </summary>
    private const string ApiVersion = "v71";

    /// <summary>
    /// The base address of the test environment, one host for every merchant.
    /// </summary>
    private const string TestBaseAddress = "https://checkout-test.adyen.com/" + ApiVersion;

    /// <summary>
    /// The part of the live host name that follows the merchant's live URL prefix.
    /// </summary>
    private const string LiveHostSuffix = "-checkout-live.adyenpayments.com";

    /// <summary>
    /// The path of the Checkout API on the live host.
    /// </summary>
    private const string LivePath = "/checkout/" + ApiVersion;

    /// <summary>
    /// Gets the base address of the environment of some options. The live host is built from the live URL prefix, which
    /// the options have already checked cannot change which host it is.
    /// </summary>
    /// <param name="options">The options of the environment.</param>
    /// <returns>The base address, without a trailing slash.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The mode of the options is not a defined mode.</exception>
    public static string BaseAddress(AdyenClientOptions options)
    {
        return options.Mode switch
        {
            AdyenMode.Test => TestBaseAddress,
            AdyenMode.Live => $"https://{options.LiveUrlPrefix}{LiveHostSuffix}{LivePath}",
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Mode, "Unknown Adyen mode."),
        };
    }

    /// <summary>
    /// Gets the path of one payment link.
    /// </summary>
    /// <param name="linkId">The payment link id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    /// <summary>Gets the base address of the Management API of a mode; it is a different host from the Checkout API.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The base address, with its version.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not known.</exception>
    public static string ManagementBaseAddress(AdyenMode mode)
    {
        return mode switch
        {
            AdyenMode.Test => TestManagementBaseAddress,
            AdyenMode.Live => LiveManagementBaseAddress,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Adyen mode."),
        };
    }

    public static string PaymentLink(string linkId)
    {
        return $"{PaymentLinks}/{Uri.EscapeDataString(linkId)}";
    }

    /// <summary>
    /// Gets the path that refunds one payment.
    /// </summary>
    /// <param name="paymentReference">
    /// The payment reference Adyen reported for the payment; escaped so it can never change the path.
    /// </param>
    /// <returns>The path.</returns>
    public static string Refunds(string paymentReference)
    {
        return $"/payments/{Uri.EscapeDataString(paymentReference)}/refunds";
    }
}
