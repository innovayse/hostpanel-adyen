using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// What a notification item says about a payment.
/// </summary>
public sealed class AdyenNotificationTests
{
    /// <summary>
    /// Builds an item with the given event code and outcome.
    /// </summary>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The outcome.</param>
    /// <returns>The item.</returns>
    private static AdyenNotification Item(string? eventCode, bool? success)
    {
        return new AdyenNotification(
            false, "psp", null, "account", "reference", "1050", "EUR", eventCode, success, "signature");
    }

    /// <summary>
    /// Only a successful authorisation, in the documented capitals, names the payment reference a refund needs.
    /// </summary>
    /// <param name="eventCode">The event code.</param>
    /// <param name="success">The outcome.</param>
    /// <param name="expected">Whether the item is a successful authorisation.</param>
    [Theory]
    [InlineData("AUTHORISATION", true, true)]
    [InlineData("authorisation", true, false)]
    [InlineData("AUTHORISATION", false, false)]
    [InlineData("AUTHORISATION", null, false)]
    [InlineData("REFUND", true, false)]
    [InlineData("CAPTURE", true, false)]
    [InlineData(null, true, false)]
    public void IsSuccessfulAuthorisation_TheEventAndTheOutcome_AreBothRequired(
        string? eventCode, bool? success, bool expected)
    {
        Assert.Equal(expected, Item(eventCode, success).IsSuccessfulAuthorisation());
    }
}
