using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.AttendanceServices;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.AttendanceServices;

/// <summary>The administrative reads through the layered repository.</summary>
public sealed class AttendanceLookupApplicationServiceTests(AttendanceLookupFixture fixture)
    : IClassFixture<AttendanceLookupFixture>
{
    /// <summary>Page boundaries and totals count only distinct participants with a recorded mark.</summary>
    [Fact]
    public async Task SearchPagesParticipantsAfterExcludingUnmarkedNamesakes()
    {
        await using var context = fixture.Store.OpenSession();
        var service = new AttendanceLookupApplicationService(
            new AttendanceLookupRepository(context), fixture.Accounts, fixture, fixture);

        var pageResult = await service.SearchParticipantsAsync(
            " Ada ", "Lovelace", new PageRequest { Page = 2, PageSize = 1 });

        pageResult.TotalCount.Should().Be(2);
        pageResult.Items.Should().ContainSingle().Which.Email.Should().Be("d-namesake@example.org");
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>Only the selected participant's current marks appear, even after the trainer's deadline.</summary>
    [Fact]
    public async Task MarkLookupReturnsOnlyCurrentMarksNewestFirst()
    {
        await using var context = fixture.Store.OpenSession();
        var service = new AttendanceLookupApplicationService(
            new AttendanceLookupRepository(context), fixture.Accounts, fixture, fixture);

        var pageResult = await service.GetParticipantMarksAsync(fixture.Participant.Value, new PageRequest());

        pageResult.Items.Select(item => item.Mark).Should().Equal("Absent", "Late");
        pageResult.Items[0].StartsAt.Should().Be(Moments.ScheduleIn(31).StartsAt);
        pageResult.Items.Should().OnlyContain(item => item.TrainingTitle == "Design" && item.CanCorrect);
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>Expired entries contribute to neither the search total nor the marks behind a saved link.</summary>
    [Fact]
    public async Task ExpiryHidesNamesakesAndDirectLookupsBeforeCleanup()
    {
        await using var context = fixture.Store.OpenSession();
        var service = new AttendanceLookupApplicationService(
            new AttendanceLookupRepository(context), fixture.Accounts, fixture, new AfterExpiry());

        var participantsResult = await service.SearchParticipantsAsync("Ada", "Lovelace", new PageRequest());
        var marksResult = await service.GetParticipantMarksAsync(fixture.Participant.Value, new PageRequest());

        participantsResult.TotalCount.Should().Be(0);
        marksResult.TotalCount.Should().Be(0);
    }

    private sealed class AfterExpiry : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Moments.ScheduleIn(31).EndsAt.AddMonths(24);
    }

    /// <summary>Time review includes a presumed day even if no participant has a mark.</summary>
    [Fact]
    public async Task ReviewFindsAnUnmarkedPresumptionByDate()
    {
        var day = await fixture.AddPresumedDayAsync();
        await using var context = fixture.Store.OpenSession();
        var service = new AttendanceLookupApplicationService(
            new AttendanceLookupRepository(context), fixture.Accounts, fixture, fixture);

        var pageResult = await service.GetTeachingTimesAsync(day, new PageRequest());
        var occurrence = pageResult.Items.Should().ContainSingle().Which;
        occurrence.Kind.Should().Be("PresumedGiven");
        occurrence.TaughtMinutes.Should().BeNull();
        occurrence.TrainingTitle.Should().Be("Design");
        (await service.GetTeachingTimesAsync(day.AddDays(1), new PageRequest())).Items.Should().BeEmpty();
    }
}
