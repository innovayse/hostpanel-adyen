using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// A stand-in for the host's plugin store: it keeps values in memory, counts the writes, and refuses a write of a new
/// key once it holds <see cref="MaxKeys"/> keys, the way the host's quota does.
/// </summary>
internal sealed class FakePluginStore : IPluginStore
{
    /// <summary>
    /// The values written so far, by key.
    /// </summary>
    private readonly Dictionary<string, string> _values = new();

    /// <summary>
    /// Gets or sets the most keys the store holds; a write of a new key beyond it throws.
    /// </summary>
    public int MaxKeys { get; set; } = int.MaxValue;

    /// <summary>
    /// Gets the values written so far, by key.
    /// </summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>
    /// Gets how many times a value was written.
    /// </summary>
    public int Writes { get; private set; }

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The key is new and the store already holds its maximum.</exception>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        if (!_values.ContainsKey(key) && _values.Count >= MaxKeys)
        {
            throw new InvalidOperationException("The plugin store quota is used up.");
        }

        _values[key] = value;
        Writes++;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(_values.Remove(key));
    }
}
