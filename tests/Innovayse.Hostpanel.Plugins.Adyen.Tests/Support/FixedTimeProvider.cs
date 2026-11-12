namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// A clock a test sets and moves, so the age of a recorded payment reference is under its control.
/// </summary>
internal sealed class FixedTimeProvider : TimeProvider
{
    /// <summary>
    /// The time the clock shows.
    /// </summary>
    private DateTimeOffset _now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Moves the clock forward.
    /// </summary>
    /// <param name="by">How far to move it.</param>
    public void Advance(TimeSpan by)
    {
        _now += by;
    }

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow()
    {
        return _now;
    }
}
