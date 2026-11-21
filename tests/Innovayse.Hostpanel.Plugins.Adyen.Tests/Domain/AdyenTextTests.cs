using Innovayse.Hostpanel.Plugins.Adyen.Domain;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The cut of free text to the length of an Adyen field.
/// </summary>
public sealed class AdyenTextTests
{
    /// <summary>
    /// A text that fits is returned as it is.
    /// </summary>
    [Fact]
    public void Truncate_ATextThatFits_IsUnchanged()
    {
        Assert.Equal("abc", AdyenText.Truncate("abc", 3));
    }

    /// <summary>
    /// A longer text is cut to the limit.
    /// </summary>
    [Fact]
    public void Truncate_ALongerText_IsCutToTheLimit()
    {
        Assert.Equal("ab", AdyenText.Truncate("abc", 2));
    }

    /// <summary>
    /// A cut between the two halves of a surrogate pair drops the first half too, so no broken character is left.
    /// </summary>
    [Fact]
    public void Truncate_ACutInsideASurrogatePair_DropsTheHalf()
    {
        Assert.Equal("a", AdyenText.Truncate("a\U0001F600b", 2));
    }
}
