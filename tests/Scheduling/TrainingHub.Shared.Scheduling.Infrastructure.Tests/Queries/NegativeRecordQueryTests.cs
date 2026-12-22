using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>What still qualifies for the alert when the outbox delivers an enrollment.</summary>
public sealed class NegativeRecordQueryTests
{
    /// <summary>Each occurrence and refusal counts once, then drops out at its own anniversary.</summary>
    [Fact]
    public async Task TheAlertCountsOnlyOtherSessionsAndExpiresEachEntryIndependently()
    {
        var participant = UserId.Generate();
        var (session, _) = Sessions.PublishedOverTwoDays();
        var prior = PublishedSessions.Enroll(session, participant);
        var sheets = session.Occurrences.OrderBy(day => day.Schedule.StartsAt)
            .Select(day => AttendanceSheet.Open(session, day.Id, [prior], day.Schedule.StartsAt).ShouldBeSuccess())
            .ToArray();
        foreach (var sheet in sheets)
        {
            var start = sheet.Schedule.StartsAt;
            sheet.RecordMark(prior.Id, AttendanceMark.Late, Cancellations.Trainer, start).ShouldBeSuccess();
            sheet.Evaluate(Evaluations.Of(prior.Id, 0, "Review", ["ArrivesLate", "NotActive"], start), session.Status)
                .ShouldBeSuccess();
        }

        var enrolledAt = sheets[1].Schedule.StartsAt;
        sheets[1].Evaluate(Evaluations.Of(prior.Id, 9, null, ["NotActive"], enrolledAt.AddMinutes(1)), session.Status)
            .ShouldBeSuccess();
        var (refusing, _) = Sessions.Published();
        var refused = PublishedSessions.Enroll(refusing, participant);
        var motive = ConductMotive.Create("ArrivesLate", null).ShouldBeSuccess();
        EnrollmentDomainService.Refuse(refusing, refused, motive, Moments.Now).ShouldBeSuccess();
        var (current, enrolled) = await EnrollAsync(participant, enrolledAt);
        EnrollmentDomainService.Refuse(current, enrolled, motive, enrolledAt).ShouldBeSuccess();

        await using var store = await SchedulingStore.CreateAsync();
        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.AddRange(session, refusing, current);
            write.Enrollments.AddRange(prior, refused, enrolled);
            write.AttendanceSheets.AddRange(sheets);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new NegativeRecordQuery(read);
        var now = enrolledAt.AddMinutes(2);
        (await read.GetAssessmentsAsync(participant, now, CancellationToken.None).ToListAsync()).Should().HaveCount(4);
        (await CountAsync(now)).Should().Be(3, "the current session is excluded and both provisional grades count");
        var expiry = Moments.Now.AddMonths(12);
        (await CountAsync(expiry.AddTicks(-1))).Should().Be(3);
        (await CountAsync(expiry)).Should().Be(2);
        (await CountAsync(sheets[0].Schedule.EndsAt.AddMonths(12))).Should().Be(1);
        (await CountAsync(sheets[1].Schedule.EndsAt.AddMonths(12))).Should().Be(0);
        (await query.CountAsync(enrolled.Id.Value, Guid.NewGuid(), now, CancellationToken.None)).Should().Be(0);
        read.ChangeTracker.Entries().Should().BeEmpty();

        Task<int> CountAsync(DateTimeOffset at)
            => query.CountAsync(enrolled.Id.Value, participant.Value, at, CancellationToken.None);
    }

    /// <summary>Use the last eligible revision at both instants, including attendance corrections.</summary>
    [Theory]
    [InlineData(2, 3, false, false, 0)]
    [InlineData(3, 2, false, false, 0)]
    [InlineData(2, 2, false, true, 0)]
    [InlineData(2, 2, true, false, 0)]
    [InlineData(2, 1, false, false, 1)]
    public async Task DeliveryRechecksTheGradeAndAttendanceWithoutAddingLaterConcerns(
        int earlier, int latest, bool absentAtEnrollment, bool absentAtDelivery, int expected)
    {
        var participant = UserId.Generate();
        var (session, _) = Sessions.Published();
        var prior = PublishedSessions.Enroll(session, participant);
        var start = session.Occurrences.Single().Schedule.StartsAt;
        var sheet = AttendanceSheet.Open(session, session.OnlyOccurrenceId(), [prior], start).ShouldBeSuccess();
        sheet.RecordMark(prior.Id, AttendanceMark.Present, Cancellations.Trainer, start).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(prior.Id, 0, "First", [], start), session.Status).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(prior.Id, earlier, "Revised", [], start.AddMinutes(1)), session.Status)
            .ShouldBeSuccess();
        if (absentAtEnrollment)
        {
            Mark(AttendanceMark.Absent, 2);
            Mark(AttendanceMark.Late, 4);
        }

        var enrolledAt = start.AddMinutes(3);
        var (current, enrolled) = await EnrollAsync(participant, enrolledAt);
        sheet.Evaluate(Evaluations.Of(prior.Id, latest, "Latest", [], start.AddMinutes(5)), session.Status)
            .ShouldBeSuccess();
        if (absentAtDelivery)
        {
            Mark(AttendanceMark.Absent, 6);
        }

        var (other, later) = await EnrollAsync(participant, enrolledAt);
        var unrelated = PublishedSessions.Enroll(other, UserId.Generate());
        var motive = ConductMotive.Create("NotActive", null).ShouldBeSuccess();
        EnrollmentDomainService.Refuse(other, unrelated, motive, Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.Refuse(other, later, motive, start.AddMinutes(6)).ShouldBeSuccess();

        await using var store = await SchedulingStore.CreateAsync();
        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.AddRange(session, current, other);
            write.Enrollments.AddRange(prior, enrolled, later, unrelated);
            write.AttendanceSheets.Add(sheet);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var count = await new NegativeRecordQuery(read)
            .CountAsync(enrolled.Id.Value, participant.Value, start.AddMinutes(7), CancellationToken.None);
        count.Should().Be(expected);

        void Mark(AttendanceMark mark, int minute)
            => sheet.RecordMark(prior.Id, mark, Cancellations.Trainer, start.AddMinutes(minute)).ShouldBeSuccess();
    }

    /// <summary>The new trainer receives one warning, never the disciplinary explanation.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExclusionCountsOnceUntilCorrectionOrTheFirstAnniversary(bool assessed)
    {
        var participant = UserId.Generate();
        var (session, _) = Sessions.Published();
        var prior = PublishedSessions.Enroll(session, participant);
        var start = session.Occurrences.Single().Schedule.StartsAt;
        var sheet = AttendanceSheet.Open(session, session.OnlyOccurrenceId(), [prior], start).ShouldBeSuccess();
        if (assessed)
        {
            sheet.RecordMark(prior.Id, AttendanceMark.Present, Cancellations.Trainer, start).ShouldBeSuccess();
            sheet.Evaluate(Evaluations.Of(prior.Id, 1, "Review", [], start), session.Status).ShouldBeSuccess();
        }

        var decision = start.AddMinutes(10);
        var motive = ExclusionMotive.Create("Theft", "Confidential explanation").ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, prior, UserId.Generate(), session.TrainerId, false, motive, decision)
            .ShouldBeSuccess();
        var now = decision.AddMinutes(2);
        var (current, enrolled) = await EnrollAsync(participant, now);
        var (earlier, previous) = await EnrollAsync(participant, start.AddMinutes(2));
        await using var store = await SchedulingStore.CreateAsync();
        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.AddRange(session, current, earlier);
            write.Enrollments.AddRange(prior, enrolled, previous);
            write.AttendanceSheets.Add(sheet);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new NegativeRecordQuery(read);
        (await CountAsync(enrolled, now)).Should().Be(1);
        (await CountAsync(previous, now)).Should().Be(assessed ? 1 : 0);
        var history = await read.GetAssessmentsAsync(participant, now, CancellationToken.None).ToListAsync();
        var entry = history.Single(item => item.IsExclusion);
        entry.RecordedAt.Should().Be(decision);
        entry.Refusal.Should().BeNull();
        entry.Evaluation.Should().BeNull();
        var expiry = decision.ToUniversalTime().AddMonths(12);
        (await CountAsync(enrolled, expiry.AddTicks(-1))).Should().Be(1);
        (await CountAsync(enrolled, expiry)).Should().Be(assessed ? 1 : 0);
        (await read.GetAssessmentsAsync(participant, expiry, CancellationToken.None).AnyAsync(item => item.IsExclusion))
            .Should().BeFalse();

        EnrollmentDomainService.Reinstate(session, prior, UserId.Generate(), true, now.AddMinutes(1), Justifications.Of("Incorrect enrollment"))
            .ShouldBeSuccess();
        read.Enrollments.Update(prior);
        await new SchedulingUnitOfWork(read).SaveChangesAsync();
        (await CountAsync(enrolled, now.AddMinutes(2))).Should().Be(assessed ? 1 : 0);

        Task<int> CountAsync(Enrollment seat, DateTimeOffset instant)
            => query.CountAsync(seat.Id.Value, participant.Value, instant, CancellationToken.None);
    }

    private static async Task<(TrainingSession Session, Enrollment Enrollment)> EnrollAsync(
        UserId participant, DateTimeOffset enrolledAt)
    {
        var session = PublishedSessions.Planned(TrainerCalendar.OpenFor(TrainerId.Generate()), days: 60);
        var period = EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(50)).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(period, Moments.Now).ShouldBeSuccess();
        var result = await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), participant, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), enrolledAt);
        return (session, result.ShouldBeSuccess());
    }
}
