using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <c>RescheduleNote</c>.
/// </summary>
public sealed class RescheduleNoteTests
{
    /// <summary>
    /// Create, a written note, is trimmed and kept.
    /// </summary>
    [Fact]
    public void Create_AWrittenNote_IsTrimmedAndKept()
    {
        RescheduleNote.Create("  Called in at seven.  ").ShouldBeSuccess().Value.Should().Be("Called in at seven.");
    }

    /// <summary>
    /// Create, blank or too long, is refused.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(RescheduleNote.MaximumLength + 1)]
    public void Create_BlankOrTooLong_IsRefused(int length)
    {
        RescheduleNote.Create(new string('a', length))
            .ShouldContainError(TrainingSessionErrorCodes.InvalidRescheduleNote);
    }
}
