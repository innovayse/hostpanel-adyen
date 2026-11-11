using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Domain;

/// <summary>
/// The words of the mode setting.
/// </summary>
public sealed class AdyenModesTests
{
    /// <summary>
    /// An empty setting means test, so a half set up plugin moves no real money.
    /// </summary>
    [Fact]
    public void Read_NoSetting_IsTest()
    {
        Assert.Equal(AdyenMode.Test, AdyenModes.Read(null));
    }

    /// <summary>
    /// The two mode words read as the setting offers them.
    /// </summary>
    /// <param name="setting">The setting.</param>
    /// <param name="expected">The name of the mode.</param>
    [Theory]
    [InlineData("test", nameof(AdyenMode.Test))]
    [InlineData("live", nameof(AdyenMode.Live))]
    public void Read_AModeWord_ReadsItsMode(string setting, string expected)
    {
        Assert.Equal(expected, AdyenModes.Read(setting).ToString());
    }

    /// <summary>
    /// Anything but a mode word is not a mode, so a typo cannot reach live money.
    /// </summary>
    /// <param name="setting">The setting.</param>
    [Theory]
    [InlineData("prod")]
    [InlineData("production")]
    [InlineData("1")]
    [InlineData("test,live")]
    [InlineData("TEST")]
    [InlineData("Live")]
    public void Read_AnythingElse_IsNotAMode(string setting)
    {
        Assert.Null(AdyenModes.Read(setting));
    }

    /// <summary>
    /// A mode is written with the word the setting uses.
    /// </summary>
    [Fact]
    public void NameOf_AMode_IsItsSettingWord()
    {
        Assert.Equal("test", AdyenModes.NameOf(AdyenMode.Test));
        Assert.Equal("live", AdyenModes.NameOf(AdyenMode.Live));
    }

    /// <summary>
    /// A mode that is not defined has no name.
    /// </summary>
    [Fact]
    public void NameOf_AnUndefinedMode_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AdyenModes.NameOf((AdyenMode)0));
    }

    /// <summary>
    /// The opposite of test is live and of live is test.
    /// </summary>
    [Fact]
    public void Opposite_AMode_IsTheOtherOne()
    {
        Assert.Equal(AdyenMode.Live, AdyenModes.Opposite(AdyenMode.Test));
        Assert.Equal(AdyenMode.Test, AdyenModes.Opposite(AdyenMode.Live));
    }

    /// <summary>
    /// A mode that is not defined has no opposite.
    /// </summary>
    [Fact]
    public void Opposite_AnUndefinedMode_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AdyenModes.Opposite((AdyenMode)0));
    }
}
