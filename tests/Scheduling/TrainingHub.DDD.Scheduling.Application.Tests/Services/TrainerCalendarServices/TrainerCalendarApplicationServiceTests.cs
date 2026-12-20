using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.TrainerCalendarServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.TrainerCalendarServices;

/// <summary>The trainer's declarations and conflicts, read through independent requests.</summary>
public sealed class TrainerCalendarApplicationServiceTests
{
    private static readonly DateOnly Day = TrainingSessionServiceTestFixture.SessionDay;
    private static readonly UnavailabilityRequest Morning = new(Day, new(9, 0), Day, new(10, 0));

    /// <summary>The initial version permits one first write. Invalid and stale edits do not change it.</summary>
    [Fact]
    public async Task PrivateCalendar_CreatesChangesAndRemovesOneDeclaration()
    {
        await using var fixture = await TrainingSessionServiceTestFixture.CreateAsync();
        var empty = await fixture.RunCalendarAsync(service => service.GetAsync());
        empty.RowVersion.Should().Equal(new byte[8]);
        var id = (await fixture.RunCalendarAsync(service =>
            service.CreateUnavailabilityAsync(Morning, empty.RowVersion))).ShouldBeSuccess();
        var stored = await fixture.RunCalendarAsync(service => service.GetAsync());
        stored.Unavailabilities.Single().Id.Should().Be(id);

        (await fixture.RunCalendarAsync(service => service.RemoveUnavailabilityAsync(id, [1])))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await fixture.RunCalendarAsync(service => service.ChangeUnavailabilityAsync(
            id, Morning with { EndsAt = Morning.StartsAt }, stored.RowVersion)))
            .ShouldContainError(TrainerCalendarErrorCodes.InvalidUnavailability);
        (await fixture.RunCalendarAsync(service => service.ChangeUnavailabilityAsync(
            id, Morning with { EndDay = Day.AddDays(1) }, stored.RowVersion))).ShouldBeSuccess();
        var changed = await fixture.RunCalendarAsync(service => service.GetAsync());
        changed.Unavailabilities.Single().EndsAt.Should().Be(stored.Unavailabilities.Single().EndsAt.AddDays(1));
        (await fixture.RunCalendarAsync(service => service.RemoveUnavailabilityAsync(id, changed.RowVersion)))
            .ShouldBeSuccess();
        (await fixture.RunCalendarAsync(service => service.GetAsync())).Unavailabilities.Should().BeEmpty();
    }

    /// <summary>Two overlapping declarations expose one conflict, and only to the caller.</summary>
    [Fact]
    public async Task ABlockedDraft_CannotBePublishedAndIsPrivate()
    {
        await using var fixture = await TrainingSessionServiceTestFixture.CreateAsync();
        var session = await fixture.AReadyDraftAsync();
        var before = await fixture.RunCalendarAsync(service => service.GetAsync());
        var id = (await fixture.RunCalendarAsync(service =>
            service.CreateUnavailabilityAsync(Morning, before.RowVersion))).ShouldBeSuccess();
        var first = await fixture.RunCalendarAsync(service => service.GetAsync());
        (await fixture.RunCalendarAsync(service =>
            service.CreateUnavailabilityAsync(Morning, first.RowVersion))).ShouldBeSuccess();
        var blocked = await fixture.RunCalendarAsync(service => service.GetAsync());
        blocked.OccurrencesToReschedule.Single().TrainingSessionId.Should().Be(session.Id);
        (await fixture.RunAsync(service => service.PublishAsync(session.Id)))
            .ShouldContainError(TrainerCalendarErrorCodes.Unavailable);

        fixture.SignInAsAnotherTrainer();
        var other = await fixture.RunCalendarAsync(service => service.GetAsync());
        other.Unavailabilities.Should().BeEmpty();
        other.OccurrencesToReschedule.Should().BeEmpty();
        (await fixture.RunCalendarAsync(service => service.RemoveUnavailabilityAsync(id, blocked.RowVersion)))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>Opening a calendar concurrently cannot overwrite the winning reservation.</summary>
    [Fact]
    public async Task AConcurrentFirstReservation_RefusesTheDeclaration()
    {
        await using var fixture = await TrainingSessionServiceTestFixture.CreateAsync();
        var result = await fixture.RunCalendarAsync(service => service.CreateUnavailabilityAsync(Morning, new byte[8]),
            new UniqueConstraintViolationException("Taken.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await fixture.ReadCalendarAsync(fixture.Caller)).Should().BeNull();
    }
}
