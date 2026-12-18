namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// A fixture whose host reads the time from a clock a test may move.
/// </summary>
/// <remarks>
/// For the facts that only exist once a moment has passed, such as the attendance sheet of a day,
/// which no one takes before the day has begun (ADR 0145). Every use case reads the clock through
/// <see cref="TimeProvider"/> and hands the instant to the domain (ADR 0113), so moving this one
/// clock moves what the host believes, and nothing is written to make the past look present.
/// </remarks>
public interface IClockSource
{
    /// <summary>
    /// The clock the host under test reads.
    /// </summary>
    TravelingClock Clock { get; }
}

/// <summary>
/// The system clock, shifted by an offset a test sets and the end of its trip removes.
/// </summary>
/// <remarks>
/// It never stops: the time keeps running from wherever the test sent it, so the host's timers,
/// its workers and its tokens keep behaving as they do in production. A trip is disposed at the end
/// of the test that took it, and the next test finds the system's time again. The suites of one
/// host share one fixture and run its tests one at a time, so no other test sees the trip.
/// </remarks>
public sealed class TravelingClock : TimeProvider
{
    private long _offsetTicks;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => System.GetUtcNow().AddTicks(Interlocked.Read(ref _offsetTicks));

    /// <summary>
    /// Sends the clock to an instant, from which the time runs on.
    /// </summary>
    /// <param name="instant">Where the clock is sent.</param>
    /// <returns>The trip; disposing it brings the clock back to the system's time.</returns>
    public IDisposable TravelTo(DateTimeOffset instant)
    {
        Interlocked.Exchange(ref _offsetTicks, (instant - System.GetUtcNow()).Ticks);

        return new Trip(this);
    }

    /// <summary>
    /// Moves the clock forward from where it stands.
    /// </summary>
    /// <param name="duration">How far.</param>
    public void Advance(TimeSpan duration) => Interlocked.Add(ref _offsetTicks, duration.Ticks);

    private sealed class Trip(TravelingClock clock) : IDisposable
    {
        public void Dispose() => Interlocked.Exchange(ref clock._offsetTicks, 0);
    }
}
