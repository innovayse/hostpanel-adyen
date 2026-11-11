namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// The memory of one route that answers like Adyen does for an idempotency key: the first answer for a key is kept and
/// given again for every repeat, and each new key gets a new answer.
/// </summary>
internal sealed class IdempotentRoute
{
    /// <summary>
    /// The answers given so far, by key.
    /// </summary>
    private readonly Dictionary<string, string> _answers = new(StringComparer.Ordinal);

    /// <summary>
    /// Makes the answer for the nth distinct key.
    /// </summary>
    private readonly Func<int, string> _bodyForNewKey;

    /// <summary>
    /// Initializes a new instance of the <see cref="IdempotentRoute"/> class.
    /// </summary>
    /// <param name="bodyForNewKey">Makes the body for the nth distinct key, counting from 1.</param>
    public IdempotentRoute(Func<int, string> bodyForNewKey)
    {
        _bodyForNewKey = bodyForNewKey;
    }

    /// <summary>
    /// Gets the body to answer a request with a key.
    /// </summary>
    /// <param name="idempotencyKey">The key of the request.</param>
    /// <returns>The body of the first answer for the key, made now if the key is new.</returns>
    public string BodyFor(string idempotencyKey)
    {
        if (!_answers.TryGetValue(idempotencyKey, out var body))
        {
            body = _bodyForNewKey(_answers.Count + 1);
            _answers[idempotencyKey] = body;
        }

        return body;
    }
}
