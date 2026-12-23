using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>Availability is assessed for the whole selection, independently of attendance mode.</summary>
public sealed class MemberCommitmentsTests
{
    private static readonly TrainingLocation Charleroi = TrainingLocation.Create(
        PostalAddress.Create("Private street", "6000", "Charleroi").ShouldBeSuccess(),
        VenueName.Create("Academy").ShouldBeSuccess()).ShouldBeSuccess();

    /// <summary>Check both sides of the second day and require fresh consent when either trip changes.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(59)]
    public void CheckAttendance_ShortTrips_RequireTheCurrentWarning(int gap)
    {
        var day = Moments.ScheduleIn(31);
        var end = day.StartsAt.AddMinutes(-gap);
        var start = day.EndsAt.AddMinutes(10);
        var before = MemberAppointment.Create(OccurrenceSchedule.Create(end.AddHours(-2), end).ShouldBeSuccess(), Charleroi)
            .ShouldBeSuccess();
        var after = MemberAppointment.Create(OccurrenceSchedule.Create(start, start.AddHours(2)).ShouldBeSuccess(), Charleroi)
            .ShouldBeSuccess();
        var venue = Deliveries.Location();

        var warning = MemberCommitments.CheckAttendance([(Moments.ScheduleIn(30), venue), (day, venue)], [after, before])
            .ShouldBeFailure().Single();

        warning.ErrorCode.Should().Be(TrainingSessionErrorCodes.TravelWarning);
        warning.ErrorMessage.Should().Contain("Academy, Charleroi").And.Contain("Brussels")
            .And.Contain($"{gap}/60 min").And.Contain("10/60 min").And.NotContain("Private street");
        warning.Acknowledgment.Should().NotBeNullOrWhiteSpace();
        MemberCommitments.CheckAttendance([(day, venue)], [before, after], Accepting(warning)).ShouldBeSuccess();
        MemberCommitments.CheckAttendance([(day, venue)], [before], Accepting(warning))
            .ShouldContainError(TrainingSessionErrorCodes.TravelWarning);
        MemberCommitments.CheckAttendance([(day, venue)], [before, MemberAppointment.Create(day, null).ShouldBeSuccess()],
            Accepting(warning)).ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
    }

    /// <summary>Recheck a moved session and include its other dates when deciding adjacency.</summary>
    [Fact]
    public void CheckAttendance_ARevisedSession_RequiresNewConsentForAdjacentTripsOnly()
    {
        var day = Moments.ScheduleIn(31);
        var end = day.StartsAt.AddMinutes(-45);
        var earlier = MemberAppointment.Create(OccurrenceSchedule.Create(end.AddHours(-2), end).ShouldBeSuccess(),
            Charleroi).ShouldBeSuccess();
        var between = OccurrenceSchedule.Create(end, day.StartsAt).ShouldBeSuccess();
        var venue = Deliveries.Location();
        var warning = MemberCommitments.CheckAttendance([(day, venue)], [earlier], sessionVersion: [1])
            .ShouldBeFailure().Single();

        MemberCommitments.CheckAttendance([(day, venue)], [earlier], Accepting(warning), sessionVersion: [2])
            .ShouldContainError(TrainingSessionErrorCodes.TravelWarning);
        MemberCommitments.CheckAttendance([(day, venue)], [earlier], otherDates: [(between, null)]).ShouldBeSuccess();
    }

    /// <summary>Exactly one hour is enough, and only neighboring different physical addresses count.</summary>
    [Fact]
    public void CheckAttendance_EnoughTimeSameAddressOrRemote_NoWarning()
    {
        var day = Moments.ScheduleIn(31);
        var adjacent = Moments.ScheduleIn(31, -3);
        var far = MemberAppointment.Create(Moments.ScheduleIn(31, -4), Charleroi).ShouldBeSuccess();
        var near = MemberAppointment.Create(adjacent, Charleroi).ShouldBeSuccess();
        var remote = MemberAppointment.Create(adjacent, null).ShouldBeSuccess();

        MemberCommitments.CheckAttendance([(day, Deliveries.Location())], [far]).ShouldBeSuccess();
        MemberCommitments.CheckAttendance([(day, null)], [near]).ShouldBeSuccess();
        MemberCommitments.CheckAttendance([(day, Deliveries.Location())], [remote]).ShouldBeSuccess();
        MemberCommitments.CheckAttendance([(day, TrainingLocation.Create(Charleroi.Address).ShouldBeSuccess())], [near])
            .ShouldBeSuccess();
    }

    /// <summary>Monday fits but the second appointment on Tuesday overlaps by thirty minutes.</summary>
    [Fact]
    public void Check_RejectsOverlapOnTheSecondDay()
    {
        var monday = new DateTimeOffset(2027, 4, 12, 10, 30, 0, TimeSpan.Zero);
        var tuesday = monday.AddDays(1);
        var first = OccurrenceSchedule.Create(monday, monday.AddMinutes(90)).ShouldBeSuccess();
        var second = OccurrenceSchedule.Create(tuesday, tuesday.AddMinutes(90)).ShouldBeSuccess();
        var commitment = OccurrenceSchedule.Create(tuesday.AddMinutes(-90), tuesday.AddMinutes(30)).ShouldBeSuccess();

        var result = MemberCommitments.Check([first, second], [commitment]);

        var error = result.ShouldBeFailure().Should().ContainSingle().Which;
        error.ErrorCode.Should().Be(TrainingSessionErrorCodes.CommitmentConflict);
        error.ErrorMessage.Should().Be("2027-04-13T09:00Z/2027-04-13T11:00Z");
    }

    /// <summary>A class may start at the moment another ends.</summary>
    [Fact]
    public void Check_AllowsAdjacentAppointments()
    {
        var noon = new DateTimeOffset(2027, 4, 12, 12, 0, 0, TimeSpan.Zero);
        var morning = OccurrenceSchedule.Create(noon.AddHours(-2), noon).ShouldBeSuccess();
        var afternoon = OccurrenceSchedule.Create(noon, noon.AddHours(2)).ShouldBeSuccess();

        MemberCommitments.Check([afternoon], [morning]).ShouldBeSuccess();
    }

    /// <summary>
    /// Each conflicting date of a selection is reported where the trainer entered it. A line that
    /// could not be read shifts no position, and a date that touches a commitment is free.
    /// </summary>
    [Fact]
    public void CheckSelection_ReportsEveryConflictAtItsPosition()
    {
        var unreadableResult = OccurrenceSchedule.Create(Moments.ScheduleIn(33).EndsAt, Moments.ScheduleIn(33).StartsAt);
        unreadableResult.ShouldBeFailure();
        Result<OccurrenceSchedule>[] selection =
        [
            Result<OccurrenceSchedule>.Success(Moments.ScheduleIn(31, hours: 1)),
            unreadableResult,
            Result<OccurrenceSchedule>.Success(Moments.ScheduleIn(30, hours: 3)),
            Result<OccurrenceSchedule>.Success(Moments.ScheduleIn(30, hours: 2))
        ];

        var errors = MemberCommitments.CheckSelection(selection, [Moments.ScheduleIn(30), Moments.ScheduleIn(31)]).ShouldBeFailure();

        errors.Should().OnlyContain(error => error.ErrorCode == TrainingSessionErrorCodes.CommitmentConflict);
        errors.Select(error => error.ItemIndex).Should().Equal(0, 3);
        MemberCommitments.CheckSelection(selection, []).ShouldBeSuccess();
    }

    private static TravelAcknowledgment Accepting(Error warning)
        => TravelAcknowledgment.TryFrom(warning.Acknowledgment, out var accepted)
            ? accepted
            : throw new InvalidOperationException("The warning carries no reference to accept.");
}
