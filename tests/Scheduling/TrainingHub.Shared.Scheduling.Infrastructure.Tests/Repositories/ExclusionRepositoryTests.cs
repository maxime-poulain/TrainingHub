using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>Reload exclusion decisions from the store without reusing tracked state.</summary>
public sealed class ExclusionRepositoryTests
{
    /// <summary>The participant's history survives exclusion and administrative correction.</summary>
    [Fact]
    public async Task Exclusion_PreservesTheRosterAndCorrectionAcrossContexts()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var days = session.Occurrences.OrderBy(item => item.FirstStart).ToArray();
        var trainer = UserId.Generate();
        var admin = UserId.Generate();
        var motive = ExclusionMotive.Create("DisturbsOthers", "Explained at the meeting").ShouldBeSuccess();
        var start = days[0].FirstStart;
        var now = start.AddHours(1);
        EnrollmentDomainService.RecordReprimand(session, enrollment, trainer, session.TrainerId, false,
            ReprimandSeverity.Serious, start, Justifications.Of("Recorded incident")).ShouldBeSuccess();
        EnrollmentDomainService.RecordReprimand(session, enrollment, trainer, session.TrainerId, false,
            ReprimandSeverity.Serious, now, Justifications.Of("Recorded incident")).ShouldBeSuccess();

        await using (var context = store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(enrollment);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using (var context = store.OpenSession())
        {
            var enrollments = new EnrollmentRepository(context);
            var held = (await enrollments.GetByIdAsync(enrollment.Id))!;
            held.ExcludedBy.Should().BeNull();
            held.ExcludedAt.Should().BeNull();
            held.ExclusionMotive.Should().BeNull();
            held.Reprimands.Should().Equal(enrollment.Reprimands);
            EnrollmentDomainService.Exclude(session, held, trainer, session.TrainerId, false, motive, now).ShouldBeSuccess();
            EnrollmentDomainService.RecordExclusionDocument(session, held, trainer, session.TrainerId, false,
                HandoverStep.Video, now).ShouldBeSuccess();
            EnrollmentDomainService.RecordExclusionDocument(session, held, trainer, session.TrainerId, false,
                HandoverStep.Refused, now).ShouldBeSuccess();
            EnrollmentDomainService.RecordExclusionDocument(session, held, trainer, session.TrainerId, false,
                HandoverStep.Electronic, now).ShouldBeSuccess();
            enrollments.Update(held);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using (var context = store.OpenSession())
        {
            var enrollments = new EnrollmentRepository(context);
            var participants = await enrollments.GetParticipantsBySessionAsync(session.Id);
            var excluded = participants.Should().ContainSingle().Which;
            excluded.ExcludedAt.Should().Be(now);
            excluded.ExcludedBy.Should().Be(trainer);
            excluded.ExclusionMotive.Should().Be(motive);
            excluded.ExclusionDocument!.CanPay.Should().BeTrue();
            excluded.ExclusionDocument.RefusedAt.Should().Be(now);
            excluded.ExclusionDocument.DeliveredBy.Should().Be(trainer);
            excluded.ExclusionDocument.SignatureRecordedBy.Should().Be(trainer);
            (await enrollments.GetConfirmedBySessionAsync(session.Id)).Should().BeEmpty();

            var sheet = AttendanceSheet.Open(session, days[0].Id, participants, now).ShouldBeSuccess();
            sheet.Entries.Should().ContainSingle().Which.Mark.Should().Be(AttendanceMark.NotRecorded);
            AttendanceSheet.Open(session, days[1].Id, participants, days[1].FirstStart)
                .ShouldBeSuccess().Entries.Should().BeEmpty();
            var reminder = await new OccurrenceReminderQuery(context).GetByEnrollmentIdAsync(enrollment.Id.Value, days[1].Id.Value);
            reminder.Should().BeNull();

            var amounts = await new ExclusionRefundQuery(context).GetByEnrollmentIdsAsync([enrollment.Id.Value, enrollment.Id.Value]);
            amounts.Should().ContainSingle().Which.Value.Should().Be(453.75m);
            EnrollmentDomainService.Reinstate(session, excluded, admin, true, now.AddMinutes(1), Justifications.Of("Wrong participant"))
                .ShouldBeSuccess();
            EnrollmentDomainService.CorrectReprimand(session, excluded, admin, true, 0,
                Justifications.Of("Incorrect attribution"), now.AddMinutes(2)).ShouldBeSuccess();
            enrollments.Update(excluded);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var restored = (await new EnrollmentRepository(read).GetByIdAsync(enrollment.Id))!;
        restored.Status.Should().Be(EnrollmentStatus.Confirmed);
        restored.ExclusionMotive.Should().BeNull();
        restored.ExcludedAt.Should().BeNull();
        restored.ExcludedBy.Should().BeNull();
        var correction = restored.CorrectedExclusions.Should().ContainSingle().Which;
        correction.Motive.Should().Be(motive);
        correction.ExcludedBy.Should().Be(trainer);
        correction.ExcludedAt.Should().Be(now);
        correction.CorrectedBy.Should().Be(admin);
        correction.CorrectedAt.Should().Be(now.AddMinutes(1));
        correction.RequiresReconciliation.Should().BeTrue();
        correction.Document!.SignatureMethod.Should().Be(HandoverStep.Electronic);
        correction.Document.RefusedBy.Should().Be(trainer);
        correction.Justification.Text.Should().Be("Wrong participant");
        restored.ExclusionDocument.Should().BeNull();
        restored.Reprimands.First().CorrectedBy.Should().Be(admin);
        restored.Reprimands.First().CorrectionReason!.Text.Should().Be("Incorrect attribution");
        restored.Reprimands.First().Justification.Text.Should().Be("Recorded incident");
        restored.Reprimands.Last().CorrectedBy.Should().BeNull();
        (await new ExclusionRefundQuery(read).GetByEnrollmentIdsAsync([enrollment.Id.Value])).Should().BeEmpty();
    }

    /// <summary>A persisted assignment spans the gap between its first and last occurrence, with an exclusive end.</summary>
    [Fact]
    public async Task ReplacementAuthority_CoversOnlyTheConfirmedWindowIncludingGaps()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var replacement = TrainerId.Generate();
        await using (var context = store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(enrollment);
            // The assignment workflow belongs to #256. Persist the confirmed fact it supplies.
            foreach (var day in session.Occurrences)
            {
                context.Entry(day).Property(item => item.ReplacementTrainerId).CurrentValue = replacement;
            }

            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var assigned = (await new TrainingSessionRepository(read).GetByIdAsync(session.Id))!;
        var participant = (await new EnrollmentRepository(read).GetByIdAsync(enrollment.Id))!;
        var days = assigned.Occurrences.OrderBy(item => item.FirstStart).ToArray();
        var start = days[0].FirstStart;
        var gap = days[0].Schedule.EndsAt.AddHours(1);
        var end = days[1].Schedule.EndsAt;
        DisciplineAuthority.CanAct(assigned, replacement, start.AddTicks(-1)).Should().BeFalse();
        DisciplineAuthority.CanAct(assigned, replacement, start).Should().BeTrue();
        DisciplineAuthority.CanAct(assigned, replacement, gap).Should().BeTrue();
        DisciplineAuthority.CanAct(assigned, replacement, end.AddTicks(-1)).Should().BeTrue();
        DisciplineAuthority.CanAct(assigned, replacement, end).Should().BeFalse();
        DisciplineAuthority.CanAct(assigned, TrainerId.Generate(), gap).Should().BeFalse();
        EnrollmentDomainService.RecordReprimand(assigned, participant, UserId.Generate(), assigned.TrainerId, false,
            ReprimandSeverity.Serious, start, Justifications.Of("First incident")).ShouldBeSuccess();
        EnrollmentDomainService.RecordReprimand(assigned, participant, UserId.Generate(), replacement, false,
            ReprimandSeverity.Minor, gap, Justifications.Of("Second incident")).ShouldBeSuccess();
        var motive = ExclusionMotive.Create("DisturbsOthers", "Disruptions continued").ShouldBeSuccess();
        EnrollmentDomainService.Exclude(assigned, participant, UserId.Generate(), replacement, false, motive, gap)
            .ShouldBeSuccess();
        participant.Status.Should().Be(EnrollmentStatus.Excluded);
    }

    /// <summary>A pending amount becomes established when the trainer closes a missing sheet.</summary>
    [Fact]
    public async Task AnAbsentParticipant_ReceivesTheSameProrationOnceDeliveryIsKnown()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var first = session.Occurrences.MinBy(item => item.FirstStart)!;
        var author = UserId.Generate();
        var decision = first.Schedule.EndsAt.AddMinutes(30);
        EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false,
            ExclusionMotive.Create("Theft", "The justified decision").ShouldBeSuccess(), decision).ShouldBeSuccess();
        await using (var context = store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(enrollment);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using (var context = store.OpenSession())
        {
            var amounts = await new ExclusionRefundQuery(context).GetByEnrollmentIdsAsync([enrollment.Id.Value]);
            amounts[enrollment.Id.Value].Should().BeNull();
            var sheet = AttendanceSheet.Open(session, first.Id, [enrollment], decision).ShouldBeSuccess();
            sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, author, decision).ShouldBeSuccess();
            sheet.Close(decision).ShouldBeSuccess();
            new AttendanceSheetRepository(context).Add(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var confirmed = await new ExclusionRefundQuery(read).GetByEnrollmentIdsAsync([enrollment.Id.Value]);
        confirmed[enrollment.Id.Value].Should().Be(272.25m);
    }
}
