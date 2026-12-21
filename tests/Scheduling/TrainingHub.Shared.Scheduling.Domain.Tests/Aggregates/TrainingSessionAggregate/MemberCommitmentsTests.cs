using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>Availability is assessed for the whole selection, independently of attendance mode.</summary>
public sealed class MemberCommitmentsTests
{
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
}
