using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The cleaning of the payment link settings: whatever the administrator saved, only what Adyen accepts is sent.
/// </summary>
public sealed class AdyenLinkOptionsTests
{
    /// <summary>A moment in the middle of a UTC day.</summary>
    private static readonly DateTimeOffset Noon = new(2026, 11, 20, 12, 34, 56, TimeSpan.Zero);

    /// <summary>
    /// Blank settings keep Adyen's own behaviour: no expiry and no method lists.
    /// </summary>
    [Fact]
    public void FromSettings_BlankSettings_KeepAdyensDefaults()
    {
        var options = AdyenLinkOptions.FromSettings(null, null, null, Noon);

        Assert.Equal(AdyenLinkOptions.Default.ExpiresAt, options.ExpiresAt);
        Assert.Null(options.ExpiresAt);
        Assert.Empty(options.AllowedPaymentMethods);
        Assert.Empty(options.BlockedPaymentMethods);
    }

    /// <summary>
    /// A link expires at the end of the day that many days ahead in UTC, so a retried creation within a day sends the same moment.
    /// </summary>
    /// <param name="days">The saved number of days.</param>
    /// <param name="expectedDay">The day the link expires at the end of.</param>
    [Theory]
    [InlineData("1", 21)]
    [InlineData("7", 27)]
    [InlineData(" 7 ", 27)]
    public void FromSettings_AValidNumberOfDays_ExpiresAtTheEndOfThatDay(string days, int expectedDay)
    {
        var first = AdyenLinkOptions.FromSettings(days, null, null, Noon);
        var later = AdyenLinkOptions.FromSettings(days, null, null, Noon.AddHours(5));

        Assert.Equal(new DateTimeOffset(2026, 11, expectedDay, 0, 0, 0, TimeSpan.Zero).AddDays(1), first.ExpiresAt);
        Assert.Equal(first.ExpiresAt, later.ExpiresAt);
    }

    /// <summary>
    /// The longest setting still ends inside the 70 days Adyen allows, measured from the creation.
    /// </summary>
    [Fact]
    public void FromSettings_TheLongestSetting_StaysInsideAdyensLimit()
    {
        var options = AdyenLinkOptions.FromSettings(AdyenLinkOptions.MaxExpiryDays.ToString(), null, null, Noon);

        Assert.True(options.ExpiresAt <= Noon.AddDays(70));
    }

    /// <summary>
    /// A number out of range, or not a whole number, keeps Adyen's default instead of making Adyen refuse the link.
    /// </summary>
    /// <param name="days">The saved text.</param>
    [Theory]
    [InlineData("0")]
    [InlineData("70")]
    [InlineData("-3")]
    [InlineData("2.5")]
    [InlineData("a week")]
    [InlineData("")]
    public void FromSettings_ANumberOutOfRangeOrNotWhole_KeepsAdyensDefault(string days)
    {
        Assert.Null(AdyenLinkOptions.FromSettings(days, null, null, Noon).ExpiresAt);
    }

    /// <summary>
    /// The method lists keep plain types only, once each, in lower case, in the order given.
    /// </summary>
    [Fact]
    public void FromSettings_TheMethodLists_KeepPlainTypesOnce()
    {
        var options = AdyenLinkOptions.FromSettings(null, "scheme, IDEAL,scheme,,bad type,paypal;x", "klarna_paynow", Noon);

        Assert.Equal(new[] { "scheme", "ideal" }, options.AllowedPaymentMethods);
        Assert.Equal(new[] { "klarna_paynow" }, options.BlockedPaymentMethods);
    }

    /// <summary>
    /// A list is cut at 50 types and a type longer than 50 characters is dropped.
    /// </summary>
    [Fact]
    public void FromSettings_ALongList_IsBoundedAndALongTypeIsDropped()
    {
        var many = string.Join(',', Enumerable.Range(0, 80).Select(number => "m" + number));
        var options = AdyenLinkOptions.FromSettings(null, many + "," + new string('a', 51), null, Noon);

        Assert.Equal(50, options.AllowedPaymentMethods.Count);
        Assert.DoesNotContain(new string('a', 51), options.AllowedPaymentMethods);
    }
}
