using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>
/// The one home of the words the <c>mode</c> setting is written with.
/// </summary>
internal static class AdyenModes
{
    /// <summary>
    /// The <c>mode</c> setting value that selects the test environment.
    /// </summary>
    private const string TestName = "test";

    /// <summary>
    /// The <c>mode</c> setting value that selects the live environment.
    /// </summary>
    private const string LiveName = "live";

    /// <summary>
    /// Reads the <c>mode</c> setting. An empty one means test, so a half set up plugin moves no real money. A word is
    /// read exactly as the setting offers it, in lower case: any other spelling is not a mode.
    /// </summary>
    /// <param name="setting">The trimmed setting, or <see langword="null"/> when it is empty.</param>
    /// <returns>The mode, or <see langword="null"/> when the setting holds anything but a mode word.</returns>
    public static AdyenMode? Read(string? setting)
    {
        if (setting is null)
        {
            return AdyenMode.Test;
        }

        return setting switch
        {
            TestName => AdyenMode.Test,
            LiveName => AdyenMode.Live,
            _ => null,
        };
    }

    /// <summary>
    /// Gets the name of a mode as the setting writes it.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static string NameOf(AdyenMode mode)
    {
        return mode switch
        {
            AdyenMode.Test => TestName,
            AdyenMode.Live => LiveName,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Adyen mode."),
        };
    }

    /// <summary>
    /// Gets the other environment.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>Live for test and test for live.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static AdyenMode Opposite(AdyenMode mode)
    {
        return mode switch
        {
            AdyenMode.Test => AdyenMode.Live,
            AdyenMode.Live => AdyenMode.Test,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Adyen mode."),
        };
    }
}
