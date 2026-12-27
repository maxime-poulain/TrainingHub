using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// ENR-108. A withdrawal somebody commits ahead of, on SQL Server, whose row versions settle the race
/// (ADR 0209). Every rival is the worker or a use case of the site, committed in a scope of its own
/// between the reads of the withdrawal and its save.
/// </summary>
public sealed class WithdrawalRaceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string Withdrew = "ParticipantWithdrew";
    private const string InvitationDue = "EnrollmentReconfirmationDue";

    // Inside the week before the first class, when the worker asks for confirmations.
    private static readonly DateTimeOffset Now = Moments.Now.AddDays(23).AddHours(12);

    /// <summary>
    /// AC-ENR-89. The invitation alone won, whatever history the enrollment carries: the same withdrawal
    /// is saved once more, gives the seats back once, tells it once and keeps the invitation.
    /// </summary>
    /// <param name="withHistory">Whether seats were changed and declined and a break was taken before.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Withdrawal_PastTheInvitationOfTheWorker_IsSavedOnceMore(bool withHistory)
    {
        var (enrollment, session) = await AnEnrollmentAsync(withHistory);
        var (result, saves) = await WithdrawAsync(enrollment, InviteAsync);

        result.ShouldBeSuccess();
        saves.Should().Be(2);

        var (stored, itsSession) = await ReadAsync(enrollment.Id);
        stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stored.WithdrawnAt.Should().Be(Now);
        stored.InvitedScheduleId.Should().Be(session.FirstScheduleId, "what the worker recorded is not written over");
        stored.SeatChanges.Should().Equal(enrollment.SeatChanges);
        stored.DeclinedOccurrences.Should().Equal(enrollment.DeclinedOccurrences);
        stored.ParticipationBreaks.Should().HaveCount(enrollment.ParticipationBreaks.Count);
        itsSession.Occupancy.Total.Should().Be(0);
        itsSession.Occurrences.Should().OnlyContain(day => day.Occupancy.Total == 0);
        (await FactsAsync(enrollment.Id, Withdrew)).Should().Be(1);
        (await FactsAsync(enrollment.Id, InvitationDue)).Should().Be(1);

        await using var delivery = database.OpenScope();
        (await delivery.ServiceProvider.GetRequiredService<IReconfirmationQuery>()
                .FindAsync(enrollment.Id.Value, session.FirstScheduleId.Value, Now, CancellationToken.None))
            .Should().BeNull("the consumer asks again before it writes to somebody who withdrew");
    }

    /// <summary>
    /// Anything else that won answers the conflict, alone or beside the invitation. A change of the
    /// enrollment is seen before a second save. One of the session alone is refused by its version.
    /// </summary>
    /// <param name="change">The use case that commits first.</param>
    /// <param name="invited">Whether the worker recorded its invitation as well.</param>
    /// <param name="saves">How many times the withdrawal is saved.</param>
    [Theory]
    [InlineData("needs", false, 1)]
    [InlineData("needs", true, 1)]
    [InlineData("seat", true, 1)]
    [InlineData("break", true, 1)]
    [InlineData("reply", true, 1)]
    [InlineData("reschedule", false, 1)]
    [InlineData("reschedule", true, 2)]
    public async Task Withdrawal_PastAnyOtherChange_AnswersTheConflict(string change, bool invited, int saves)
    {
        var (enrollment, session) = await AnEnrollmentAsync(withHistory: true);
        var (result, tried) = await WithdrawAsync(enrollment, async () =>
        {
            if (invited)
            {
                await InviteAsync();
            }

            (await ChangeAsync(change, enrollment, session)).ShouldBeSuccess();
        });

        await ShouldHaveChangedNothingAsync(result, enrollment, session);
        tried.Should().Be(saves);
    }

    /// <summary>A withdrawal overtaken twice answers the conflict. There is no third save.</summary>
    [Fact]
    public async Task Withdrawal_OvertakenAgain_AnswersTheConflict()
    {
        var (enrollment, session) = await AnEnrollmentAsync(withHistory: false);
        var (result, saves) = await WithdrawAsync(enrollment, InviteAsync,
            async () => (await ChangeAsync("needs", enrollment, session)).ShouldBeSuccess());

        await ShouldHaveChangedNothingAsync(result, enrollment, session);
        saves.Should().Be(2);
    }

    /// <summary>Only a withdrawal accepts the invitation: every other change its participant makes is saved once.</summary>
    /// <param name="change">The change the invitation is committed ahead of.</param>
    [Theory]
    [InlineData("needs")]
    [InlineData("no needs")]
    [InlineData("seat")]
    [InlineData("decline")]
    [InlineData("break")]
    [InlineData("reply")]
    public async Task AnyOtherChange_PastTheInvitationOfTheWorker_AnswersTheConflict(string change)
    {
        var (enrollment, session) = await AnEnrollmentAsync(withHistory: false);
        if (change == "no needs")
        {
            (await ChangeAsync("needs", enrollment, session)).ShouldBeSuccess();
        }
        else if (change == "decline")
        {
            (await ChangeAsync("reschedule", enrollment, session)).ShouldBeSuccess();
        }

        OvertakenUnitOfWork? overtaken = null;
        var result = await ChangeAsync(change, enrollment, session,
            unitOfWork => overtaken = new OvertakenUnitOfWork(unitOfWork, InviteAsync));

        result.ShouldContainError(change == "reply" ? EnrollmentErrorCodes.ReconfirmationOutdated : ErrorCodes.ConcurrencyConflict);
        overtaken!.Saves.Should().Be(1);
        (await ReadAsync(enrollment.Id)).Enrollment.InvitedScheduleId.Should().NotBeNull("the worker did commit first");
    }

    private async Task ShouldHaveChangedNothingAsync(Result result, Enrollment enrollment, TrainingSession session)
    {
        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);

        var (stored, itsSession) = await ReadAsync(enrollment.Id);
        stored.Status.Should().Be(EnrollmentStatus.Confirmed);
        stored.WithdrawnAt.Should().BeNull();
        itsSession.Occupancy.Total.Should().Be(session.Occupancy.Total);
        (await FactsAsync(enrollment.Id, Withdrew)).Should().Be(0);
    }

    // The withdrawal both stacks call, with the reaction that announces it.
    private async Task<(Result Result, int Saves)> WithdrawAsync(Enrollment enrollment, params Func<Task>[] rivals)
    {
        using var host = database.Compose(services => services
            .AddScoped<PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler>()
            .AddScoped<IDomainEventDispatcher, WithdrawalDispatcher>());
        await using var scope = host.Services.CreateAsyncScope();
        var unitOfWork = new OvertakenUnitOfWork(scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>(), rivals);

        var result = await EnrollmentChange.WithdrawAsync(
            scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>(),
            scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>(),
            unitOfWork, enrollment.Id.Value, refundExpected: false, enrollment.Participant, Now);
        return (result, unitOfWork.Saves);
    }

    // One pass of the reminder worker over the enrollments that are owed an invitation.
    private async Task InviteAsync()
    {
        await using var scope = database.OpenScope();
        (await new ReconfirmationInvitations(
                scope.ServiceProvider.GetRequiredService<IReconfirmationInvitations>(),
                scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>(),
                scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>(),
                new StoppedClock()).StageDueAsync(100, CancellationToken.None))
            .Should().BePositive();
    }

    private async Task<Result> ChangeAsync(
        string change, Enrollment enrollment, TrainingSession session,
        Func<ISchedulingUnitOfWork, ISchedulingUnitOfWork>? overtaken = null)
    {
        await using var scope = database.OpenScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var enrollments = scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>();
        unitOfWork = overtaken?.Invoke(unitOfWork) ?? unitOfWork;
        var id = enrollment.Id.Value;
        var participant = enrollment.Participant;
        TrainingOccurrence[] days = [.. session.Occurrences.OrderBy(day => day.Schedule.StartsAt)];
        BreakOccurrenceRequest Shown(int day) => new(days[day].Id.Value, days[day].Schedule.StartsAt);
        var moved = DateOnly.FromDateTime(days[4].Schedule.StartsAt.AddDays(7).Date);

        return change switch
        {
            "needs" => await EnrollmentChange.RequestAccommodationsAsync(
                sessions, enrollments, unitOfWork, new EveryAccount(), id, ["LargePrint"], true, participant, Now),
            "no needs" => await EnrollmentChange.DeleteAccommodationRequestAsync(
                sessions, enrollments, unitOfWork, id, participant),
            "seat" => await EnrollmentChange.ChangeSeatAsync(
                sessions, enrollments, unitOfWork, id, days[3].Id.Value, "Remote", participant, Now),
            "decline" => await EnrollmentChange.DeclineOccurrenceAsync(
                sessions, enrollments, unitOfWork, id, days[4].Id.Value,
                OccurrenceSchedule.CreateInBrusselsTime(moved, new TimeOnly(9, 0), new TimeOnly(12, 0)).ShouldBeSuccess().StartsAt,
                participant, Now),
            "break" => await ParticipationBreakChange.RequestAsync(
                sessions, enrollments, unitOfWork, id, new ParticipationBreakRequest([Shown(2)], Shown(3)), participant, Now,
                CancellationToken.None),
            "reply" => await EnrollmentChange.ReconfirmAsync(
                sessions, enrollments, unitOfWork, id, session.FirstScheduleId.Value, participant, Now, CancellationToken.None),
            "reschedule" => await OwnTrainingSessionChange.RescheduleAsync(
                sessions, scope.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>(), unitOfWork, session.TrainerId,
                session.Id.Value, days[4].Id, UserId.Generate(),
                RequestedReschedule.Create(moved, new TimeOnly(9, 0), new TimeOnly(12, 0), "Planned", null).ShouldBeSuccess(),
                Now, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, "No use case by that name."),
        };
    }

    // One participant in five weekly classes. With a history, they changed seat for one class, declined
    // another that moved and missed a third on break.
    private async Task<(Enrollment Enrollment, TrainingSession Session)> AnEnrollmentAsync(bool withHistory)
    {
        var (session, calendar) = Sessions.PublishedWeekly();
        var enrollment = (await EnrollmentDomainService.EnrollAsync(
                session, EnrollmentId.Generate(), UserId.Generate(), null, DeliveryChoice.Onsite,
                new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now))
            .ShouldBeSuccess();

        if (withHistory)
        {
            var later = Moments.Now.AddHours(1);
            TrainingOccurrence[] days = [.. session.Occurrences.OrderBy(day => day.Schedule.StartsAt)];
            EnrollmentDomainService.ChangeSeat(session, enrollment, days[0].Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
            TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, days[1].Id, Moments.ScheduleIn(38),
                RescheduleReason.Planned, UserId.Generate(), later).ShouldBeSuccess();
            EnrollmentDomainService.DeclineOccurrence(session, enrollment, days[1].Id, days[1].Schedule.StartsAt, later)
                .ShouldBeSuccess();
            Breaks.Take(session, enrollment, missed: 2, back: 3).ShouldBeSuccess();
            EnrollmentDomainService.ReturnFromBreak(session, enrollment, later).ShouldBeSuccess();
        }

        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>().Add(calendar);
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
        scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        return (enrollment, session);
    }

    private async Task<(Enrollment Enrollment, TrainingSession Session)> ReadAsync(EnrollmentId id)
    {
        await using var scope = database.OpenScope();
        var enrollment = (await scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetByIdAsync(id))!;
        var session = (await scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>()
            .GetByIdAsync(enrollment.TrainingSessionId))!;
        return (enrollment, session);
    }

    private async Task<int> FactsAsync(EnrollmentId id, string name)
    {
        await using var scope = database.OpenScope();
        var enrollment = id.Value.ToString();
        return await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Set<OutboxMessage>()
            .CountAsync(message => message.Name == name && message.Payload.Contains(enrollment));
    }

    private sealed class WithdrawalDispatcher(IServiceProvider services) : IDomainEventDispatcher
    {
        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            foreach (var withdrawal in domainEvents.OfType<ParticipantWithdrewDomainEvent>())
            {
                await services.GetRequiredService<PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler>()
                    .Handle(withdrawal, cancellationToken);
            }
        }
    }

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class EveryAccount : IAccountSearch
    {
        public Task<bool> ExistsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<AccountNameMatchDto>> FindNamesAsync(
            string firstname, string lastname, int offset, int count, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<AccountMatchDto>> FindByNameAsync(
            string firstname, string lastname, int offset, int count, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
