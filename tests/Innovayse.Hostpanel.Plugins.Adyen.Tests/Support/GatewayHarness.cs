using System.Net;
using Innovayse.Hostpanel.Plugins.Adyen.Application;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// A gateway wired to the fake Adyen, a fake store and test mode settings, ready for one test.
/// </summary>
internal sealed class GatewayHarness
{
    /// <summary>
    /// The test API key every harness is configured with; tests assert it never leaks.
    /// </summary>
    public const string TestApiKey = "AQEtest-key-VALUE-0001";

    /// <summary>
    /// The live API key a test saves with <see cref="LiveSettings"/>; tests assert it never leaks.
    /// </summary>
    public const string LiveApiKey = "AQElive-key-VALUE-0002";

    /// <summary>
    /// The test merchant account every harness is configured with.
    /// </summary>
    public const string TestMerchantAccount = "AcmeTest";

    /// <summary>
    /// The live merchant account saved with <see cref="LiveSettings"/>.
    /// </summary>
    public const string LiveMerchantAccount = "AcmeLive";

    /// <summary>
    /// The test webhook HMAC key every harness is configured with, as the hexadecimal text the Customer Area shows.
    /// </summary>
    public const string TestHmacKey = "44782DEF547AAA06C910C43932B1EB0C71FC68D9D0C057550C48EC2ACF6BA056";

    /// <summary>
    /// The live webhook HMAC key saved with <see cref="LiveSettings"/>.
    /// </summary>
    public const string LiveHmacKey = "0A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F9";

    /// <summary>
    /// The live URL prefix saved with <see cref="LiveSettings"/>.
    /// </summary>
    public const string LiveUrlPrefix = "1797a841fbb37ca7-acme";

    /// <summary>
    /// Initializes the harness.
    /// </summary>
    /// <param name="overrides">Settings to replace; a <see langword="null"/> value removes the setting.</param>
    public GatewayHarness(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            [Key(AdyenConfigKeys.Mode)] = "test",
            [Key(AdyenConfigKeys.Currency)] = "EUR",
            [Key(AdyenConfigKeys.TestApiKey)] = TestApiKey,
            [Key(AdyenConfigKeys.TestMerchantAccount)] = TestMerchantAccount,
            [Key(AdyenConfigKeys.TestHmacKey)] = TestHmacKey,
        };
        foreach (var (name, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[Key(name)] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var http = new HttpClient(Handler);
        Gateway = new AdyenPaymentGateway(configuration, Logger, http, Store, Clock);
    }

    /// <summary>
    /// Gets the settings that set up the live environment beside the test one; mix them into the overrides of a
    /// harness.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> LiveSettings { get; } = new Dictionary<string, string?>
    {
        [AdyenConfigKeys.LiveApiKey] = LiveApiKey,
        [AdyenConfigKeys.LiveMerchantAccount] = LiveMerchantAccount,
        [AdyenConfigKeys.LiveHmacKey] = LiveHmacKey,
        [AdyenConfigKeys.LiveUrlPrefix] = LiveUrlPrefix,
    };

    /// <summary>
    /// Gets the fake Adyen the gateway talks to.
    /// </summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>
    /// Gets the logger the gateway writes to, which keeps every entry for assertions.
    /// </summary>
    public CapturingLogger<AdyenPaymentGateway> Logger { get; } = new();

    /// <summary>
    /// Gets the plugin store the gateway reads payment references from and the webhook writes them to.
    /// </summary>
    public FakePluginStore Store { get; } = new();

    /// <summary>
    /// Gets the clock the gateway measures the age of a recorded payment reference with; a test moves it.
    /// </summary>
    public FakeTimeProvider Clock { get; } = new(AdyenSamples.ClockStart);

    /// <summary>
    /// Gets the gateway under test.
    /// </summary>
    public AdyenPaymentGateway Gateway { get; }

    /// <summary>
    /// Records the payment reference of the sample payment, the way the webhook does.
    /// </summary>
    /// <returns>A task that completes when it is recorded.</returns>
    public async Task RecordPaymentReferenceAsync()
    {
        var delivery = AdyenSamples.Delivery(AdyenSamples.Notification());
        var reply = await Gateway.HandleAsync(delivery, CancellationToken.None);
        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
    }

    /// <summary>
    /// Builds a set of overrides that is <see cref="LiveSettings"/> plus some more.
    /// </summary>
    /// <param name="more">The settings to add or replace.</param>
    /// <returns>The overrides.</returns>
    public static IReadOnlyDictionary<string, string?> LiveWith(params (string Key, string? Value)[] more)
    {
        var overrides = new Dictionary<string, string?>(LiveSettings);
        foreach (var (key, value) in more)
        {
            overrides[key] = value;
        }

        return overrides;
    }

    /// <summary>
    /// Builds the full configuration key of a setting, the way the SDK base class reads it.
    /// </summary>
    /// <param name="name">The setting key.</param>
    /// <returns>The key.</returns>
    private static string Key(string name)
    {
        return $"integration:{AdyenPaymentGateway.PluginId}:{name}";
    }
}
