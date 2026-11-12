using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// A stand-in for the host's plugin store: it keeps values in memory, counts the writes, refuses a write of a new key
/// once it holds <see cref="MaxKeys"/> keys, the way the host's quota does, and can be told to fail the write of one
/// key or to let calls interleave, so a test can reach the failures and races a real store has.
/// </summary>
internal sealed class FakePluginStore : IPluginStore
{
    /// <summary>
    /// The values written so far, by key.
    /// </summary>
    private readonly Dictionary<string, string> _values = new();

    /// <summary>
    /// The writes and removals made so far, in order, each as <c>set key</c> or <c>remove key</c>.
    /// </summary>
    private readonly List<string> _operations = new();

    /// <summary>
    /// Gets or sets the most keys the store holds; a write of a new key beyond it throws.
    /// </summary>
    public int MaxKeys { get; set; } = int.MaxValue;

    /// <summary>
    /// Gets or sets a key whose write fails, or <see langword="null"/> for none.
    /// </summary>
    public string? FailingKey { get; set; }

    /// <summary>
    /// Gets or sets a value that makes every call wait briefly before it acts, so calls made at the same time
    /// interleave the way they do against a real store.
    /// </summary>
    public bool Interleave { get; set; }

    /// <summary>
    /// Gets the values written so far, by key.
    /// </summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>
    /// Gets the writes and removals made so far, in order, each as <c>set key</c> or <c>remove key</c>.
    /// </summary>
    public IReadOnlyList<string> Operations => _operations;

    /// <summary>
    /// Gets how many times a value was written.
    /// </summary>
    public int Writes { get; private set; }

    /// <inheritdoc/>
    public async Task<string?> GetAsync(string key, CancellationToken ct)
    {
        await PauseAsync(ct);
        return _values.TryGetValue(key, out var value) ? value : null;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// The key is the failing one, or it is new and the store already holds its maximum.
    /// </exception>
    public async Task SetAsync(string key, string value, CancellationToken ct)
    {
        await PauseAsync(ct);
        if (string.Equals(key, FailingKey, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The write of this key fails.");
        }

        if (!_values.ContainsKey(key) && _values.Count >= MaxKeys)
        {
            throw new InvalidOperationException("The plugin store quota is used up.");
        }

        _values[key] = value;
        _operations.Add("set " + key);
        Writes++;
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        await PauseAsync(ct);
        _operations.Add("remove " + key);
        return _values.Remove(key);
    }

    /// <summary>
    /// Waits briefly when the store is set to interleave calls.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the call may go on.</returns>
    private async Task PauseAsync(CancellationToken ct)
    {
        if (Interleave)
        {
            await Task.Delay(1, ct);
        }
    }
}
