using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// A private database for the make-ups booked before a proposal held a place, and the way back (ADR 0211).
/// </summary>
public sealed class HeldPlacesMigrationTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string BeforeHolds = "20261222173015_StoreRoomClosures";

    private static readonly TrainingId Training = TrainingId.Create(Guid.CreateVersion7());
    private static readonly DateTimeOffset Asked = Moments.ScheduleIn(days: 31).StartsAt;

    /// <summary>
    /// The guests of every class already booked are counted as the domain counts them, whatever became of that class. A
    /// place held for an answer did not exist before, and the proposal that loses it can still be confirmed.
    /// </summary>
    [Fact]
    public async Task ExistingMakeUps_CountTheirGuests_WhateverBecameOfTheirClass()
    {
        string[] stories = ["Booked", "BookedRemotely", "Missed", "SessionCanceledAfterTheClass", "MovedWhileUnderWay", "ClassCanceled", "Moved", "Proposed"];
        var stored = new List<(string Story, TrainingSessionId Host, MakeUpId MakeUp, (int Onsite, int Guests, int Remote) Places)>();
        foreach (var story in stories)
        {
            stored.Add(await StoreAsync(story));
        }

        stored.Select(row => (row.Story, row.Places)).Should().Equal(
            ("Booked", (2, 1, 0)), ("BookedRemotely", (1, 0, 1)), ("Missed", (2, 1, 0)), ("SessionCanceledAfterTheClass", (2, 1, 0)),
            ("MovedWhileUnderWay", (2, 1, 0)), ("ClassCanceled", (0, 0, 0)), ("Moved", (2, 1, 0)), ("Proposed", (2, 1, 0)));

        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        await context.GetService<IMigrator>().MigrateAsync(BeforeHolds);
        foreach (var (story, host, _, _) in stored)
        {
            var taken = await context.Database.SqlQuery<int>($"""
                SELECT COALESCE(MAX([OnsiteSeatsTaken]), 0) AS [Value] FROM [scheduling].[TrainingOccurrence]
                WHERE [TrainingSessionId] = {host.Value} AND [Id] IN (SELECT [HostOccurrenceId] FROM [scheduling].[MakeUp])
                """).SingleAsync();
            taken.Should().Be(story is "BookedRemotely" or "Moved" or "Proposed" ? 1 : story is "ClassCanceled" ? 0 : 2, story);
        }

        await context.GetService<IMigrator>().MigrateAsync();

        foreach (var (story, host, makeUpId, places) in stored)
        {
            await using var fresh = database.OpenScope();
            var makeUp = await MakeUpAsync(fresh, makeUpId);
            var isAwaited = story is "Moved" or "Proposed";
            Places(await SessionAsync(fresh, host), makeUp).Should().Be(isAwaited ? (1, 0, 0) : places, story);
            makeUp.SpentProposals.Should().Be(SpentProposals.None, "everybody starts with three proposals");
            if (isAwaited)
            {
                makeUp.Seat.Should().BeNull();
                await ConfirmAsync(fresh, makeUp);
                Places(await SessionAsync(fresh, host), makeUp).Should().Be((2, 1, 0));
            }
        }
    }

    private async Task<(string, TrainingSessionId, MakeUpId, (int, int, int))> StoreAsync(string story)
    {
        var (session, enrollment, sheet) = Missed();
        var (host, calendar) = Host();
        var hostClass = host.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        var enrolled = Enroll(host);
        var makeUp = await RequestAsync(session, enrollment, sheet, [], [], Asked);
        (await EnrollmentDomainService.ProposeMakeUpAsync(
            host, hostClass.Id, makeUp, enrollment, host.TrainerId, new EnrollmentQuestions(), Asked)).ShouldBeSuccess();
        if (story is not "Proposed")
        {
            (await EnrollmentDomainService.ConfirmMakeUpAsync(host, makeUp, enrollment, [makeUp], [], hostClass.Schedule.StartsAt,
                story is "BookedRemotely" ? DeliveryChoice.Remote : DeliveryChoice.Onsite, [], null, new EnrollmentQuestions(), Asked)).ShouldBeSuccess();
        }

        var begun = hostClass.Schedule.StartsAt.AddMinutes(30);
        var later = Moments.ScheduleIn(days: 43);
        AttendanceSheet? hostSheet = null;
        MakeUp? next = null;
        switch (story)
        {
            case "Missed":
                hostSheet = AttendanceSheet.Open(host, hostClass.Id, [enrolled], hostClass.Schedule.StartsAt, [makeUp]).ShouldBeSuccess();
                hostSheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), hostClass.Schedule.StartsAt).ShouldBeSuccess();
                hostSheet.Close(hostClass.Schedule.EndsAt).ShouldBeSuccess();
                next = await RequestAsync(session, enrollment, sheet, [makeUp], [hostSheet], hostClass.Schedule.EndsAt);
                break;
            case "SessionCanceledAfterTheClass":
                TrainingSessionPlanningDomainService.Cancel(host, calendar, Cancellations.ByTheTrainer(hostClass.Schedule.EndsAt)).ShouldBeSuccess();
                break;
            case "MovedWhileUnderWay" or "Moved":
                var at = story is "Moved" ? Asked : begun;
                TrainingSessionPlanningDomainService.RescheduleOccurrence(
                    host, calendar, hostClass.Id, later, RescheduleReason.Unforeseen, UserId.Generate(), at).ShouldBeSuccess();
                EnrollmentDomainService.MoveMakeUp(host, makeUp, at).ShouldBeSuccess();
                break;
            case "ClassCanceled":
                TrainingSessionPlanningDomainService.CancelOccurrence(host, calendar, hostClass.Id, Cancellations.ByTheTrainer(Asked), []).ShouldBeSuccess();
                EnrollmentDomainService.ReopenMakeUp(host, makeUp, Asked).ShouldBeSuccess();
                break;
            default:
                break;
        }

        makeUp.Status.Should().Be(story switch
        {
            "Missed" => MakeUpStatus.Missed,
            "ClassCanceled" => MakeUpStatus.Requested,
            "Moved" or "Proposed" => MakeUpStatus.Proposed,
            _ => MakeUpStatus.Booked
        });
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        context.AddRange(session, enrollment, sheet, host, enrolled, makeUp);
        context.AddRange(new object?[] { hostSheet, next }.OfType<object>());
        await context.SaveChangesAsync();

        return (story, host.Id, makeUp.Id, Places(host, makeUp));
    }

    private static (int Onsite, int Guests, int Remote) Places(TrainingSession host, MakeUp makeUp)
        => host.Occurrences.SingleOrDefault(day => day.Id == makeUp.Host!.TrainingOccurrenceId) is { Occupancy: var occupancy }
            ? (occupancy.Onsite, occupancy.OnsiteGuests, occupancy.Remote)
            : (0, 0, 0);

    private static async Task ConfirmAsync(AsyncServiceScope scope, MakeUp makeUp)
    {
        var enrollment = (await scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetByIdAsync(makeUp.EnrollmentId))!;
        var host = await SessionAsync(scope, makeUp.Host!.TrainingSessionId);
        (await EnrollmentDomainService.ConfirmMakeUpAsync(host, makeUp, enrollment, [makeUp], [], makeUp.Host.StartsAt,
            DeliveryChoice.Onsite, [], null, new EnrollmentQuestions(), Asked)).ShouldBeSuccess();
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private static async Task<TrainingSession> SessionAsync(AsyncServiceScope scope, TrainingSessionId id)
        => (await scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(id))!;

    private static async Task<MakeUp> MakeUpAsync(AsyncServiceScope scope, MakeUpId id)
        => (await scope.ServiceProvider.GetRequiredService<IMakeUpRepository>().GetByIdAsync(id))!;

    private static async Task<MakeUp> RequestAsync(TrainingSession session, Enrollment enrollment, AttendanceSheet sheet,
        IReadOnlyCollection<MakeUp> earlier, IReadOnlyCollection<AttendanceSheet> hostSheets, DateTimeOffset now)
        => (await EnrollmentDomainService.RequestMakeUpAsync(MakeUpId.Generate(), session, enrollment, sheet, earlier, hostSheets, null,
            new EnrollmentQuestions(), now)).ShouldBeSuccess();

    private static (TrainingSession Session, Enrollment Enrollment, AttendanceSheet Sheet) Missed()
    {
        var planned = Sessions.ReadyDraft(Deliveries.Hybrid(), Training, Moments.ScheduleIn(days: 30));
        planned.Session.PublishOnOffer(planned.Calendar, Moments.Now).ShouldBeSuccess();
        var enrollment = Enroll(planned.Session);
        var day = planned.Session.Occurrences.Single();
        enrollment.ChangeAbsence(planned.Session, day.Id, enrollment.Participant, false, Moments.Now).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(planned.Session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), day.Schedule.StartsAt).ShouldBeSuccess();
        sheet.Close(day.Schedule.EndsAt).ShouldBeSuccess();

        return (planned.Session, enrollment, sheet);
    }

    private static PlannedSession Host()
    {
        var host = Sessions.ReadyDraft(Deliveries.Hybrid(), Training, Moments.ScheduleIn(days: 36));
        TrainingSessionPlanningDomainService.PlanOccurrence(
            host.Session, host.Calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 50), Moments.Now).ShouldBeSuccess();
        host.Session.PublishOnOffer(host.Calendar, Moments.Now).ShouldBeSuccess();

        return host;
    }

    private static Enrollment Enroll(TrainingSession session)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now).GetAwaiter().GetResult().ShouldBeSuccess();
}
