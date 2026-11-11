using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Adyen.Application;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>The icon file path inside the package, as the manifest names it.</summary>
    private const string IconPath = "assets/icon.svg";

    /// <summary>The namespace every SVG element must be in.</summary>
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>Reads the manifest the way the SDK types describe it: camelCase names, enum names in any case.</summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest copied next to the test assembly.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        return JsonSerializer.Deserialize<PluginManifest>(text, Options) ?? throw new InvalidOperationException("The manifest did not read.");
    }

    /// <summary>The manifest declares version 2, a payment plugin, and the id the code reads its settings under.</summary>
    [Fact]
    public void Manifest_DeclaresAV2PaymentPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Payment, manifest.Type);
        Assert.Equal(AdyenPaymentGateway.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest declares the one callback the plugin answers and the endpoints capability that goes with it, the gateway
    /// implements the endpoint interface, and no panel route is declared.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresOnlyTheWebhookCallback()
    {
        var manifest = Load();

        Assert.Equal(new[] { PluginCapabilities.Endpoints }, manifest.Capabilities.ToArray());
        var route = Assert.Single(manifest.Api.Callbacks);
        Assert.Equal(PluginRouteMethod.Post, route.Method);
        Assert.Equal(AdyenWebhookEndpoint.Route, route.Path);
        Assert.Empty(manifest.Api.CallbackProblems());
        Assert.Empty(manifest.Api.Client);
        Assert.Empty(manifest.Api.Admin);
        Assert.True(typeof(IPluginEndpoints).IsAssignableFrom(typeof(AdyenPaymentGateway)));
    }

    /// <summary>The manifest lists no external origin, since the payer is sent away to Adyen's page and nothing of it is embedded in the host.</summary>
    [Fact]
    public void Manifest_ListsNoExternalOrigins()
    {
        Assert.Empty(Load().ExternalOrigins);
    }

    /// <summary>The gateway claims the cancel capability, since a payment link can be expired while it is unpaid.</summary>
    [Fact]
    public void Gateway_IsAPaymentCancelPlugin()
    {
        Assert.True(typeof(IPaymentCancelPlugin).IsAssignableFrom(typeof(AdyenPaymentGateway)));
    }

    /// <summary>The public constructor asks for the plugin's own store, which is how the host knows to hand it one.</summary>
    [Fact]
    public void Gateway_AsksTheHostForItsStore()
    {
        var constructors = typeof(AdyenPaymentGateway).GetConstructors();

        var constructor = Assert.Single(constructors);
        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(IPluginStore));
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var sdk = typeof(AdyenPaymentGateway).Assembly.GetReferencedAssemblies().Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version?.Major);
    }

    /// <summary>The entry point names the gateway class, and that class implements the payment contract.</summary>
    [Fact]
    public void Manifest_EntryPointIsThePaymentGateway()
    {
        var manifest = Load();

        var type = typeof(AdyenPaymentGateway).Assembly.GetType(manifest.EntryPoint);

        Assert.Equal(typeof(AdyenPaymentGateway), type);
        Assert.True(typeof(IPaymentPlugin).IsAssignableFrom(type));
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(AdyenPaymentGateway).Assembly.GetName().Version ?? throw new InvalidOperationException("The assembly has no version.");

        Assert.Equal(Version.Parse(Load().Version), new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build));
    }

    /// <summary>The settings are typed: the keys and the HMAC keys are secrets, the accounts and the prefix are text, and the mode is a select of test and live.</summary>
    [Fact]
    public void Manifest_DeclaresTypedSettings()
    {
        var settings = Load().GetSettings().ToDictionary(s => s.Key);

        foreach (var secret in new[] { AdyenConfigKeys.TestApiKey, AdyenConfigKeys.TestHmacKey, AdyenConfigKeys.LiveApiKey, AdyenConfigKeys.LiveHmacKey })
        {
            Assert.Equal(PluginSettingType.Secret, settings[secret].Type);
            Assert.False(settings[secret].Required);
        }

        foreach (var text in new[] { AdyenConfigKeys.TestMerchantAccount, AdyenConfigKeys.LiveMerchantAccount, AdyenConfigKeys.LiveUrlPrefix })
        {
            Assert.Equal(PluginSettingType.Text, settings[text].Type);
            Assert.False(settings[text].Required);
        }

        var mode = settings[AdyenConfigKeys.Mode];
        Assert.Equal(PluginSettingType.Select, mode.Type);
        Assert.True(mode.Required);
        Assert.Equal(new[] { "test", "live" }, mode.Options.Select(o => o.Value).ToArray());
        Assert.Equal("test", mode.Default);

        Assert.Equal(PluginSettingType.Select, settings[AdyenConfigKeys.Currency].Type);
    }

    /// <summary>Every setting key the code reads is declared, and nothing is declared that the code ignores.</summary>
    [Fact]
    public void Manifest_DeclaresExactlyTheKeysTheCodeReads()
    {
        var declared = Load().GetSettings().Select(s => s.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var read = new[]
        {
            AdyenConfigKeys.Mode,
            AdyenConfigKeys.Currency,
            AdyenConfigKeys.TestApiKey,
            AdyenConfigKeys.TestMerchantAccount,
            AdyenConfigKeys.TestHmacKey,
            AdyenConfigKeys.LiveApiKey,
            AdyenConfigKeys.LiveMerchantAccount,
            AdyenConfigKeys.LiveHmacKey,
            AdyenConfigKeys.LiveUrlPrefix,
        }.OrderBy(k => k, StringComparer.Ordinal).ToArray();

        Assert.Equal(read, declared);
    }

    /// <summary>Every currency the select offers is one the code can convert, none is offered twice, and the default is one of them.</summary>
    [Fact]
    public void Manifest_OffersOnlyCurrenciesTheCodeCanConvert()
    {
        var currency = Load().GetSettings().Single(s => s.Key == AdyenConfigKeys.Currency);
        var offered = currency.Options.Select(o => o.Value).ToList();

        Assert.Equal(offered.Count, offered.Distinct().Count());
        Assert.All(offered, alpha => Assert.NotNull(AdyenCurrencies.FromAlpha(alpha)));
        Assert.Contains(currency.Default, offered);
    }

    /// <summary>The select defaults are real options.</summary>
    [Fact]
    public void Manifest_SelectDefaultsAreOptions()
    {
        foreach (var setting in Load().GetSettings().Where(s => s.Type == PluginSettingType.Select))
        {
            Assert.Contains(setting.Default, setting.Options.Select(o => o.Value));
        }
    }

    /// <summary>English, Russian and Armenian define the same keys, none of them empty.</summary>
    [Fact]
    public void Manifest_DefinesTheSameTextKeysInEveryLanguage()
    {
        var locales = Load().Locales;

        Assert.Equal(new[] { "en", "hy", "ru" }, locales.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        foreach (var (name, texts) in locales)
        {
            Assert.Equal(
                locales["en"].Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
                texts.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            Assert.All(texts.Values, text => Assert.False(string.IsNullOrWhiteSpace(text), $"A text of locale {name} is empty."));
        }
    }

    /// <summary>Every label and description of a setting is a text key that exists in the English locale.</summary>
    [Fact]
    public void Manifest_SettingTextsAreKeysOfTheEnglishLocale()
    {
        var manifest = Load();

        foreach (var setting in manifest.GetSettings())
        {
            Assert.Contains(setting.Label, manifest.Locales["en"].Keys);
            Assert.NotNull(setting.Description);
            Assert.Contains(setting.Description, manifest.Locales["en"].Keys);
        }
    }

    /// <summary>
    /// The manifest names an icon inside the package, a hex colour for the fallback block, and the icon file ships
    /// and is a plain SVG: an <c>svg</c> root, no script, no event handler and no reference outside the document.
    /// </summary>
    [Fact]
    public void Manifest_IconIsAPlainSvgInsideThePackage()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json")));
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        Assert.Equal(IconPath, icon);
        Assert.Matches("^#[0-9a-fA-F]{6}$", manifest.RootElement.GetProperty("color").GetString());

        var path = Path.Combine(AppContext.BaseDirectory, IconPath);
        Assert.True(File.Exists(path), "The icon named by plugin.json must ship beside the manifest.");

        // XDocument.Load refuses a DTD by default, so an entity cannot pull in anything external.
        var root = System.Xml.Linq.XDocument.Load(path).Root ?? throw new InvalidOperationException("The icon has no root.");
        Assert.Equal("svg", root.Name.LocalName);
        Assert.Equal(SvgNamespace, root.Name.NamespaceName);
        Assert.Equal("img", root.Attribute("role")?.Value);
        Assert.Equal("Adyen", root.Elements().Single(element => element.Name.LocalName == "title").Value);

        var forbidden = new[] { "script", "foreignObject", "iframe", "object", "embed", "image", "a", "animate", "set" };
        foreach (var element in root.DescendantsAndSelf())
        {
            Assert.DoesNotContain(element.Name.LocalName, forbidden);

            foreach (var attribute in element.Attributes())
            {
                Assert.False(attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase), $"Event handler {attribute.Name.LocalName} is not allowed.");

                if (attribute.Name.LocalName.Equals("href", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.StartsWith("#", attribute.Value);
                }

                if (attribute.Name.LocalName != "xmlns" && attribute.Name.NamespaceName != "http://www.w3.org/2000/xmlns/")
                {
                    Assert.DoesNotContain("javascript:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("http:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("https:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("data:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }
}
