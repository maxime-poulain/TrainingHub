using System.Collections.Concurrent;
using System.Diagnostics;
using AwesomeAssertions;
using TrainingHub.Shared.Infrastructure.Outbox;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Outbox;

/// <summary>
/// Behavior covered for <c>OutboxTelemetry</c> — the helper that reopens an envelope's stored
/// trace as a link on the delivery's own root span (ADR 0097).
/// </summary>
public sealed class OutboxTelemetryTests
{
    private const string Name = "Deliver TrainerCreated";

    /// <summary>
    /// Start delivery activity, with a stored context, links the delivery to it.
    /// </summary>
    [Fact]
    public void StartDeliveryActivity_WithAStoredContext_LinksTheDeliveryToIt()
    {
        const string traceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

        var activity = Deliver(traceParent);

        // Its own trace, pointing at its origin: a root span carrying one link, never a child —
        // the request that committed the fact has long answered, and a retry minutes later cannot
        // honestly claim to still be part of it.
        activity.DisplayName.Should().Be(Name);
        activity.Parent.Should().BeNull();
        activity.ParentId.Should().BeNull();

        var link = activity.Links.Should().ContainSingle().Subject;
        link.Context.TraceId.ToHexString().Should().Be("0af7651916cd43dd8448eb211c80319c");
        link.Context.SpanId.ToHexString().Should().Be("b7ad6b7169203331");
    }

    /// <summary>
    /// Start delivery activity, with no stored context, starts a plain root.
    /// </summary>
    [Fact]
    public void StartDeliveryActivity_WithNoStoredContext_StartsAPlainRoot()
    {
        var activity = Deliver(traceParent: null);

        // The delivery is worth watching even when its origin was never traced.
        activity.ParentId.Should().BeNull();
        activity.Links.Should().BeEmpty();
    }

    /// <summary>
    /// Start delivery activity, with a context that does not parse, ignores it.
    /// </summary>
    [Fact]
    public void StartDeliveryActivity_WithAContextThatDoesNotParse_IgnoresIt()
    {
        var activity = Deliver("not-a-traceparent");

        activity.Links.Should().BeEmpty();
    }

    /// <summary>
    /// Start delivery activity, inside an ambient activity, still starts a root.
    /// </summary>
    [Fact]
    public void StartDeliveryActivity_InsideAnAmbientActivity_StillStartsARoot()
    {
        // Whatever the worker's poll happens to run under must not adopt the delivery: the root
        // claim has to survive an ambient activity somebody adds around the loop later.
        using var ambient = new Activity("ambient").Start();

        var activity = Deliver(traceParent: null);

        activity.ParentId.Should().BeNull();
    }

    // Starts and stops one delivery under a listener, and answers the activity this fact started.
    // The listener hears the whole outbox source, and the dispatcher's tests, which run beside
    // these, start activities on it too: a fact that counted what the listener heard failed
    // whenever one of theirs stopped in between. So each fact reads the activity it started, and
    // checks only that the listener heard that one, from a queue other threads may write to.
    private static Activity Deliver(string? traceParent)
    {
        var stopped = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "TrainingHub.Outbox",
            Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);

        var activity = OutboxTelemetry.StartDeliveryActivity(Name, traceParent);
        activity?.Dispose();

        activity.Should().NotBeNull("a listener samples the outbox's source, so a delivery starts an activity");
        stopped.Should().Contain(activity, "the delivery's activity is the one the listener heard stop");

        return activity;
    }
}
