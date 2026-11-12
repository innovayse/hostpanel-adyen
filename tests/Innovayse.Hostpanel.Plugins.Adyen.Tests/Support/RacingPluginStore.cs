namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// A store in which another delivery writes the entry between the check and the atomic write, so the write loses.
/// </summary>
internal sealed class RacingPluginStore : FakePluginStore
{
    /// <summary>
    /// The key the other delivery writes.
    /// </summary>
    private readonly string _key;

    /// <summary>
    /// The value the other delivery writes.
    /// </summary>
    private readonly string _winner;

    /// <summary>
    /// Initializes a new instance of the <see cref="RacingPluginStore"/> class.
    /// </summary>
    /// <param name="key">The key the other delivery writes.</param>
    /// <param name="winner">The value the other delivery writes.</param>
    public RacingPluginStore(string key, string winner)
    {
        _key = key;
        _winner = winner;
    }

    /// <inheritdoc/>
    public override async Task<bool> SetIfAbsentAsync(
        string key, string value, TimeSpan? timeToLive, CancellationToken ct)
    {
        await base.SetIfAbsentAsync(_key, _winner, timeToLive, ct);
        return await base.SetIfAbsentAsync(key, value, timeToLive, ct);
    }
}
