using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What a decision about one occurrence changes, and what it leaves to the rest of the session
/// (ADR 0194, ADR 0195, ADR 0199).
/// </summary>
/// <remarks>
/// Asked of the compiled domain itself. Which reader meets a canceled occurrence, or which place a
/// day is held in, follows from what the session answers here.
/// </remarks>
public sealed class OccurrenceDecisionRules
{
    /// <summary>
    /// A canceled occurrence, leaves the session's schedule and is still owed, and the last one stays.
    /// </summary>
    /// <remarks>
    /// Kept among the occurrences, it would have to be excluded by every reader that counts, plans
    /// or settles one. Dropped from what is owed, it would take money from whoever enrolled before.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0194",
        "one occurrence can be canceled while another was given or is still to come; it leaves the session's occurrences and is owed to whoever enrolled before")]
    public void ACanceledOccurrence_LeavesTheSchedule_IsStillOwed_AndIsNeverTheLast()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var cancellation = Cancellations.ByTheTrainer(Moments.Now);

        TrainingSessionPlanningDomainService.CancelOccurrence(session, calendar, days[0].Id, cancellation, []).ShouldBeSuccess();

        session.Occurrences.Should().Equal([days[1]], "nothing that counts, plans or settles an occurrence may meet a canceled one (ADR 0194)");
        LostTeaching.Since(Moments.Now.AddDays(-1), session.CanceledOccurrences, []).Canceled.Should().Be(days[0].Schedule.Duration,
            "whoever enrolled before was promised it (ADR 0194)");
        LostTeaching.Since(Moments.Now.AddDays(1), session.CanceledOccurrences, []).Should().Be(LostTeaching.None,
            "whoever enrolled after was not (ADR 0194)");
        TrainingSessionPlanningDomainService.CancelOccurrence(session, calendar, days[1].Id, cancellation, [])
            .ShouldContainError(TrainingSessionErrorCodes.LastOccurrence);
    }

    /// <summary>
    /// An occurrence held elsewhere, moves alone.
    /// </summary>
    /// <remarks>
    /// The session's own place is what its participants agreed to, and ordinary edits stay frozen by
    /// the first of them. A move that wrote it would relocate every other day with this one.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0195",
        "one occurrence of a published session may be held in another place until it begins, and the session's own place, mode and other occurrences stay as they are")]
    public void AnOccurrenceHeldElsewhere_MovesAlone()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var agreed = session.Delivery;

        TrainingSessionPlanningDomainService.ChangeVenue(session, calendar, days[0].Id, Deliveries.Elsewhere(),
            Deliveries.BurstPipe(), UserId.Generate(), Moments.Now).ShouldBeSuccess();

        days[0].ReplacementVenue.Should().Be(Deliveries.Elsewhere());
        days[1].ReplacementVenue.Should().BeNull("the other days are held where they were agreed (ADR 0195)");
        session.Delivery.Should().Be(agreed, "the session's own place stays the agreed one (ADR 0195)");
    }

    /// <summary>
    /// A break, changes who is expected at an occurrence and never who holds its seat.
    /// </summary>
    /// <remarks>
    /// The two were one fact until a break could tell them apart. A break that released a seat could
    /// refuse the return, and one the sheet ignored would be recorded as an absence.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0199",
        "a participant on break keeps the seat of every occurrence they miss, and is expected at none of them, from the approval of the session's trainer until the return they named")]
    public void ABreak_ChangesWhoIsExpected_AndNeverWhoHoldsASeat()
    {
        var (session, _) = Sessions.PublishedWeekly();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var seats = days.Select(day => day.Occupancy).ToArray();
        BreakOccurrence Shown(int day) => BreakOccurrence.Create(days[day].Id, days[day].Schedule.StartsAt).ShouldBeSuccess();

        EnrollmentDomainService.RequestBreak(session, enrollment, [Shown(1), Shown(2)], Shown(3), Moments.Now).ShouldBeSuccess();
        Expected(days[1]).Should().Be(1, "a request changes nothing before its approval (ADR 0199)");
        EnrollmentDomainService.DecideBreak(session, enrollment, session.TrainerId, Moments.Now, true, Moments.Now).ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed, "the participant is still enrolled (ADR 0199)");
        days.Select(day => day.Occupancy).Should().Equal(seats, "the return must never find the room full (ADR 0199)");
        days.Select(Expected).Should().Equal([1, 0, 0, 1, 1], "a break covers the classes it names, until the return (ADR 0199)");

        int Expected(TrainingOccurrence day)
            => AttendanceSheet.Open(session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess().Entries.Count;
    }
}
