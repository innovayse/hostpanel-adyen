using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The check that a payment page belongs to Adyen.
/// </summary>
public sealed class AdyenHostsTests
{
    /// <summary>
    /// An https address on an Adyen domain or one of its subdomains is Adyen's.
    /// </summary>
    /// <param name="url">The address.</param>
    [Theory]
    [InlineData("https://test.adyen.link/PL123")]
    [InlineData("https://adyen.link/PL123")]
    [InlineData("https://acme.pay.adyen.com/pay/PL123")]
    [InlineData("HTTPS://TEST.ADYEN.LINK/PL123")]
    public void IsAdyenHttpsUrl_AnAdyenHttpsAddress_IsTrue(string url)
    {
        Assert.True(AdyenHosts.IsAdyenHttpsUrl(url));
    }

    /// <summary>
    /// A plain http address, a look-alike host, a different host, a relative address and no address are refused.
    /// </summary>
    /// <param name="url">The address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/PL123")]
    [InlineData("http://test.adyen.link/PL123")]
    [InlineData("https://adyen.link.evil.example/PL123")]
    [InlineData("https://evil-adyen.link/PL123")]
    [InlineData("https://evil.example/adyen.link")]
    [InlineData("https://adyen.com.evil.example/")]
    public void IsAdyenHttpsUrl_AnythingElse_IsFalse(string? url)
    {
        Assert.False(AdyenHosts.IsAdyenHttpsUrl(url));
    }
}
