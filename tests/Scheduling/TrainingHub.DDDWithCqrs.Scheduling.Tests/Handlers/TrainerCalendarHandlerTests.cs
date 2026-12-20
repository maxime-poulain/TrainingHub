using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.ChangeUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.CreateUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.RemoveUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>The same trainer's commands and queries, each in its own scope.</summary>
public sealed class TrainerCalendarHandlerTests
{
    private static readonly DateOnly Day = new(2027, 3, 15);

    /// <summary>A command carries the identifier that a later query reads.</summary>
    [Fact]
    public async Task PrivateCalendar_CreatesChangesAndRemovesOneDeclaration()
    {
        await using var fixture = await TrainingSessionCommandTestFixture.CreateAsync();
        var empty = await fixture.GetCalendarAsync();
        empty.RowVersion.Should().Equal(new byte[8]);
        var create = Morning(empty.RowVersion);
        (await fixture.SendAsync(create)).ShouldBeSuccess();
        var stored = await fixture.GetCalendarAsync();
        stored.Unavailabilities.Single().Id.Should().Be(create.UnavailabilityId);
        (await fixture.SendAsync(new RemoveUnavailabilityCommand
        {
            UnavailabilityId = create.UnavailabilityId,
            ExpectedVersion = [1]
        })).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await fixture.SendAsync(new ChangeUnavailabilityCommand
        {
            UnavailabilityId = create.UnavailabilityId,
            ExpectedVersion = stored.RowVersion,
            StartDay = Day,
            StartsAt = new(9, 0),
            EndDay = Day.AddDays(1),
            EndsAt = new(10, 0)
        })).ShouldBeSuccess();
        var changed = await fixture.GetCalendarAsync();
        changed.Unavailabilities.Single().EndsAt.Should().Be(stored.Unavailabilities.Single().EndsAt.AddDays(1));
        (await fixture.SendAsync(new RemoveUnavailabilityCommand
        {
            UnavailabilityId = create.UnavailabilityId,
            ExpectedVersion = changed.RowVersion
        })).ShouldBeSuccess();
        (await fixture.GetCalendarAsync()).Unavailabilities.Should().BeEmpty();
    }

    /// <summary>Conflicts are derived from private declarations, with no change to the session.</summary>
    [Fact]
    public async Task ABlockedDraft_CannotBePublishedAndIsPrivate()
    {
        await using var fixture = await TrainingSessionCommandTestFixture.CreateAsync();
        var sessionId = await fixture.AReadyDraftAsync();
        var create = Morning((await fixture.GetCalendarAsync()).RowVersion);
        (await fixture.SendAsync(create)).ShouldBeSuccess();
        var blocked = await fixture.GetCalendarAsync();
        blocked.OccurrencesToReschedule.Single().TrainingSessionId.Should().Be(sessionId);
        (await fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId }))
            .ShouldContainError(TrainerCalendarErrorCodes.Unavailable);

        fixture.SignInAsAnotherTrainer();
        var other = await fixture.GetCalendarAsync();
        other.OccurrencesToReschedule.Should().BeEmpty();
        other.Unavailabilities.Should().BeEmpty();
        (await fixture.SendAsync(new RemoveUnavailabilityCommand
        {
            UnavailabilityId = create.UnavailabilityId,
            ExpectedVersion = blocked.RowVersion
        })).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>The read hides expired intervals without requiring another write.</summary>
    [Fact]
    public async Task AnExpiredDeclaration_DisappearsAtItsExclusiveEnd()
    {
        await using var fixture = await TrainingSessionCommandTestFixture.CreateAsync();
        (await fixture.SendAsync(Morning((await fixture.GetCalendarAsync()).RowVersion))).ShouldBeSuccess();
        fixture.Now = (await fixture.GetCalendarAsync()).Unavailabilities.Single().EndsAt;
        (await fixture.GetCalendarAsync()).Unavailabilities.Should().BeEmpty();
    }

    /// <summary>A concurrent reservation changes the calendar version even when no declaration changed.</summary>
    [Fact]
    public async Task AConcurrentReservation_RefusesTheDeclaration()
    {
        await using var fixture = await TrainingSessionCommandTestFixture.CreateAsync();
        await fixture.AReadyDraftAsync();
        var result = await fixture.SendAsync(Morning((await fixture.GetCalendarAsync()).RowVersion),
            new ConcurrencyConflictException("Lost.", new InvalidOperationException()));
        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await fixture.GetCalendarAsync()).Unavailabilities.Should().BeEmpty();
    }

    /// <summary>Every command refuses an empty identifier.</summary>
    [Fact]
    public void EmptyIdentifiers_AreRefusedByAllThreeValidators()
    {
        new CreateUnavailabilityCommandValidator().Validate(new CreateUnavailabilityCommand
        { UnavailabilityId = Guid.Empty, ExpectedVersion = [] }).IsValid.Should().BeFalse();
        new ChangeUnavailabilityCommandValidator().Validate(new ChangeUnavailabilityCommand
        { ExpectedVersion = [] }).IsValid.Should().BeFalse();
        new RemoveUnavailabilityCommandValidator().Validate(new RemoveUnavailabilityCommand
        { ExpectedVersion = [] }).IsValid.Should().BeFalse();
    }

    private static CreateUnavailabilityCommand Morning(byte[] version) => new()
    {
        ExpectedVersion = version,
        StartDay = Day,
        StartsAt = new(9, 0),
        EndDay = Day,
        EndsAt = new(10, 0)
    };
}
