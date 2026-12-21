using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Catalog.Api.Controllers;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Offer;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What anybody may read of a training's sessions, and the one place that decides which (ADR 0128).
/// </summary>
public sealed class SessionOfferRules
{
    /// <summary>
    /// The words an open session's contract must not carry: each names what only a participant needs
    /// on the day, or what only the trainer reads.
    /// </summary>
    private static readonly string[] ParticipantsOnlyWords =
        ["Url", "Instructions", "Street", "PostalCode", "Minimum", "Trainer", "Reschedule", "Note"];

    /// <summary>
    /// No contract Scheduling answers a visitor, carries what only a participant or the trainer reads.
    /// </summary>
    /// <remarks>
    /// Read off the open controllers' actions and walked into every property they reach, as the
    /// catalog's twin rule does (ADR 0070): adding <c>Street</c> or a room's address to the offer
    /// breaks no build and no test otherwise, and it would publish to anybody how to walk in.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0128",
        "anybody reads when, how, where and at what price a session is offered, and how many seats are left — never how to get in")]
    public void NoOpenSessionContract_CarriesWhatOnlyAParticipantReads() =>
        Answered()
            .SelectMany(contract => contract
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => (Contract: contract, Property: property)))
            .Selected("property an open session contract answers with")
            .SelectMany(entry => ParticipantsOnlyWords
                .Where(word => entry.Property.Name.Contains(word, StringComparison.Ordinal))
                .Select(word =>
                    $"{entry.Contract.Name}.{entry.Property.Name} carries '{word}'. A visitor reads when, " +
                    "how, where and at what price; how to get in is for whoever holds a seat, and what " +
                    "the trainer decided is the trainer's read (ADR 0128)"))
            .ShouldHold();

    /// <summary>
    /// Which sessions are offered, and in which order, is decided in one place for both stacks.
    /// </summary>
    /// <remarks>
    /// Read off the compiled bodies: the layered repository and the CQRS handler both call
    /// <see cref="OfferedSessions.OfferedFor"/>, and nothing else filters sessions for the offer. A
    /// second definition would agree today and diverge the day a reason to hide a session is added
    /// to one of them.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0128",
        "which sessions are offered, and in which order, is defined once for both stacks: published, open to newcomers, the enrollment not closed, closing soonest first")]
    public void TheOffer_IsDefinedOnce_ForBothStacks()
    {
        var callers = CompiledCalls.To(Solution.Backend, nameof(OfferedSessions), nameof(OfferedSessions.OfferedFor))
            .Select(caller => caller.Owner.Split('.')[^1])
            .Distinct()
            .ToList();

        callers.Should().BeEquivalentTo(
            ["TrainingSessionRepository", "GetOfferedSessionsByTrainingIdQueryHandler"],
            "each stack reads the offer through the one definition, and nothing else selects it (ADR 0128)");
    }

    /// <summary>Every contract Scheduling's open controllers answer, and everything reachable from one.</summary>
    private static IEnumerable<Type> Answered()
    {
        var found = new HashSet<Type>();

        var roots = Solution.Hosts
            .SelectMany(host => host.DeclaredTypes())
            .Where(type => typeof(AnonymousControllerBase).IsAssignableFrom(type)
                           && !typeof(CatalogControllerBase).IsAssignableFrom(type)
                           && !type.IsAbstract)
            .SelectMany(controller => controller.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .SelectMany(action => action
                .GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
                .Select(answer => answer.Type)
                .Append(action.ReturnType));

        foreach (var root in roots)
        {
            Walk(root, found);
        }

        found.Should().NotBeEmpty("Scheduling answers a visitor; a rule that finds no contract checks nothing");

        return found;
    }

    private static void Walk(Type type, HashSet<Type> found)
    {
        var subject = type;

        while (subject.IsGenericType)
        {
            subject = subject.GetGenericArguments()[0];
        }

        if (subject.Namespace?.StartsWith("TrainingHub.Shared.Scheduling.Api", StringComparison.Ordinal) != true
            || !found.Add(subject))
        {
            return;
        }

        foreach (var property in subject.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            Walk(property.PropertyType, found);
        }
    }

    /// <summary>
    /// A participant, reads the access of their own seat alone.
    /// </summary>
    /// <remarks>
    /// Asked of the one definition both stacks and the confirmation use, over a hybrid session that
    /// has both a place and a remote room: a seat reads its own half, a withdrawn enrollment reads
    /// nothing, and the session read before any enrollment is known publishes nothing (ADR 0138).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0138",
        "the holder of a confirmed enrollment reads how to get in from their own seat, and nobody else reads it")]
    public void AParticipant_ReadsTheAccessOfTheirOwnSeatAlone()
    {
        var (session, _) = Sessions.Published(Deliveries.Hybrid());
        var everything = SessionAccess.Of(session.Delivery);

        var onsite = SessionAccess.For("Confirmed", ["Onsite"], everything);
        var remote = SessionAccess.For("Confirmed", ["Remote"], everything);

        onsite!.RemoteUrl.Should().BeNull("a seat in the room reads the place, not the remote room (ADR 0138)");
        onsite.Street.Should().NotBeNull("a seat in the room reads where to go");
        remote!.Street.Should().BeNull("a seat in the remote room reads the remote room, not the street (ADR 0138)");
        remote.RemoteUrl.Should().NotBeNull("a seat in the remote room reads how to join");
        SessionAccess.For("Withdrawn", ["Onsite"], everything).Should().BeNull(
            "an enrollment that no longer takes part reads nothing (ADR 0138)");
        session.ToEnrollmentSessionDto().Access.Should().BeNull(
            "a session read before its enrollment is known gives nobody a way in (ADR 0138)");
    }
    /// <summary>
    /// A changed remote room, is announced once a seat is taken.
    /// </summary>
    /// <remarks>
    /// Asked of the session itself, the one place that knows whether it is published, whether
    /// anybody holds a seat and what the room was: a new room after the first seat raises the event,
    /// and the same change before it, or on a draft, raises nothing (ADR 0139).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0139",
        "a change to the remote room's address or instructions, once a published session has a seat taken, is announced")]
    public void AChangedRemoteRoom_IsAnnouncedOnceASeatIsTaken()
    {
        var newRoom = DeliveryConfiguration.Create(
                DeliveryMode.Remote,
                remoteAccess: Deliveries.RemoteRoom("https://meet.example.com/room-2"))
            .ShouldBeSuccess();
        var joined = Sessions.WithAnEnrollment(Deliveries.Remote());
        var empty = Sessions.Published(Deliveries.Remote());
        var draft = Sessions.ReadyDraft(Deliveries.Remote());

        foreach (var (session, calendar) in new[] { joined, empty, draft })
        {
            session.ClearDomainEvents();
            TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, newRoom, Moments.Now).ShouldBeSuccess();
        }

        joined.Session.DomainEvents.OfType<RemoteAccessChangedDomainEvent>().Should().ContainSingle(
            "the participants in the room must hear that its address changed (ADR 0139)");
        empty.Session.DomainEvents.Should().BeEmpty("before the first seat, nobody is there to tell (ADR 0139)");
        draft.Session.DomainEvents.Should().BeEmpty("a draft is offered to nobody (ADR 0139)");
    }

    /// <summary>The last end stops activity independently of attendance settlement.</summary>
    [Fact]
    [ArchitectureRule("0166", "a confirmed enrollment ceases to be active at the last scheduled end")]
    public void ConfirmationAloneCannotKeepAnEnrollmentActive()
    {
        var (session, _) = Sessions.WithAnEnrollment();
        var end = session.Occurrences.Max(day => day.Schedule.EndsAt);
        EnrollmentStatus.Confirmed.IsActiveAt(session.Status, end, end.AddTicks(-1)).Should().BeTrue();
        EnrollmentStatus.Confirmed.IsActiveAt(session.Status, end, end).Should().BeFalse();
    }

    /// <summary>
    /// A former slot, keeps no enrollment active and ends none.
    /// </summary>
    /// <remarks>
    /// Asked of the session, the one place that says what is still scheduled, and of the one
    /// definition of activity both stacks read. Beside a day that kept its date, that day alone keeps
    /// a confirmed seat active. Once every day awaits a new date nothing is scheduled: the seat is
    /// neither active nor over before, inside and after a former slot, it awaits new dates, and the
    /// session both stacks read marks each slot as a former one (ADR 0186).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0186",
        "the former slot of an occurrence that awaits a new date is no appointment: it keeps no enrollment active, ends none, gives no way in and is announced to nobody as a date")]
    public void AFormerSlot_KeepsNoEnrollmentActive_AndEndsNone()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var kept = days[0].Schedule;
        var former = days[1].Schedule;

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[1].Id, Moments.Now).ShouldBeSuccess();

        session.LastScheduledEnd.Should().Be(kept.EndsAt, "a former slot is no scheduled end (ADR 0186)");
        EnrollmentStatus.Confirmed.IsActiveAt(session.Status, session.LastScheduledEnd, kept.EndsAt.AddTicks(-1)).Should().BeTrue(
            "the day that kept its date keeps the enrollment active until it ends (ADR 0166)");
        foreach (var now in new[] { kept.EndsAt, former.StartsAt, former.EndsAt.AddTicks(-1), former.EndsAt })
        {
            EnrollmentStatus.Confirmed.IsActiveAt(session.Status, session.LastScheduledEnd, now).Should().BeFalse(
                "a former slot keeps no enrollment active (ADR 0186)");
            EnrollmentStatus.Confirmed.AwaitsNewDatesAt(session.Status, session.LastScheduledEnd, days[1].AwaitsNewDate, now)
                .Should().BeTrue("a former slot ends no enrollment, whose seat awaits new dates (ADR 0186)");
        }

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[0].Id, Moments.Now).ShouldBeSuccess();

        session.FirstScheduledStart.Should().BeNull("a former slot is announced to nobody as the day the session begins (ADR 0186)");
        session.LastScheduledEnd.Should().BeNull("once every occurrence awaits a new date, nothing is scheduled (ADR 0186)");
        session.ToEnrollmentSessionDto().Occurrences.Should().OnlyContain(
            day => day.Postponed, "both stacks read which slots are former ones, so that none gives a way in (ADR 0186)");
    }
}
