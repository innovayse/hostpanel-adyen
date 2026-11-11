using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The check that keeps an error code from a failed call short and plain before it is logged or shown.
/// </summary>
public sealed class AdyenErrorCodesTests
{
    /// <summary>
    /// A short code of letters, digits, hyphens, underscores and dots is kept as it is, up to the longest allowed.
    /// </summary>
    /// <param name="raw">The code.</param>
    [Theory]
    [InlineData("905")]
    [InlineData("000")]
    [InlineData("validation.error-1_A")]
    public void Read_AShortToken_IsKept(string raw)
    {
        Assert.Equal(raw, AdyenErrorCodes.Read(raw));
        Assert.Equal(
            new string('9', AdyenErrorCodes.MaxLength),
            AdyenErrorCodes.Read(new string('9', AdyenErrorCodes.MaxLength)));
    }

    /// <summary>
    /// A missing, empty, too long or not plain code is dropped, so no body text reaches a log or a message.
    /// </summary>
    /// <param name="raw">The code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("905 ")]
    [InlineData("9\n5")]
    [InlineData("<b>")]
    [InlineData("١٢٣")]
    public void Read_AnythingElse_IsDropped(string? raw)
    {
        Assert.Null(AdyenErrorCodes.Read(raw));
    }

    /// <summary>
    /// A code one character over the limit is dropped.
    /// </summary>
    [Fact]
    public void Read_ACodeOneCharacterTooLong_IsDropped()
    {
        Assert.Null(AdyenErrorCodes.Read(new string('9', AdyenErrorCodes.MaxLength + 1)));
    }
}
