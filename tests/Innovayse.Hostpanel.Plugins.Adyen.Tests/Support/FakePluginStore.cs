using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// A stand-in for the host's plugin store that supports the advanced capabilities: the SDK's in-memory store, which
/// applies the host's key rules, quota and time to live, with a count of the values written so a test can tell that
/// nothing was written.
/// </summary>
internal class FakePluginStore : InMemoryPluginStore
{
    /// <summary>
    /// Gets how many times a value was written.
    /// </summary>
    public int Writes { get; private set; }

    /// <inheritdoc/>
    public override Task SetAsync(string key, string value, CancellationToken ct)
    {
        Writes++;
        return base.SetAsync(key, value, ct);
    }

    /// <inheritdoc/>
    public override async Task<bool> SetIfAbsentAsync(
        string key, string value, TimeSpan? timeToLive, CancellationToken ct)
    {
        var written = await base.SetIfAbsentAsync(key, value, timeToLive, ct);
        if (written)
        {
            Writes++;
        }

        return written;
    }

    /// <summary>
    /// Reads a value.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when there is none.</returns>
    public Task<string?> ValueOfAsync(string key)
    {
        return GetAsync(key, CancellationToken.None);
    }

    /// <summary>
    /// Lists every key the store holds.
    /// </summary>
    /// <returns>The live keys, up to the most the host lists in one call.</returns>
    public async Task<IReadOnlyList<string>> KeysAsync()
    {
        return await ListKeysAsync(string.Empty, PluginStoreLimits.MaxListLimit, CancellationToken.None);
    }
}
