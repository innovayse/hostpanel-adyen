using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// A stand-in for the plugin store of a host that lacks the advanced capabilities: it exposes only
/// <see cref="IPluginStore"/>, over the SDK's in-memory store.
/// </summary>
internal sealed class PlainPluginStore : IPluginStore
{
    /// <summary>
    /// The store every call is forwarded to.
    /// </summary>
    private readonly InMemoryPluginStore _inner = new();

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return _inner.GetAsync(key, ct);
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        return _inner.SetAsync(key, value, ct);
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return _inner.RemoveAsync(key, ct);
    }
}
