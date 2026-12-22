using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// The values a disciplinary decision is made of, refused before they reach an enrollment (ADR 0188).
/// </summary>
public sealed class DisciplineValueTests
{
    /// <summary>
    /// Create, blank text, is refused, and spaces around a real one are dropped.
    /// </summary>
    [Fact]
    public void Justification_SaysSomethingAndIsTrimmed()
    {
        DisciplinaryJustification.Create("  ").ShouldContainError(EnrollmentErrorCodes.InvalidExplanation);

        DisciplinaryJustification.Create("  Repeated interruptions ").ShouldBeSuccess().Text.Should().Be("Repeated interruptions");
    }

    /// <summary>
    /// Create, a known name, is either a meeting, a signature or the refusal.
    /// </summary>
    [Theory]
    [InlineData("InPerson", true, false)]
    [InlineData("Video", true, false)]
    [InlineData("Refused", false, false)]
    [InlineData("Handwritten", false, true)]
    [InlineData("Electronic", false, true)]
    public void HandoverStep_KnowsWhatItAttests(string name, bool meeting, bool signature)
    {
        var step = HandoverStep.Create(name).ShouldBeSuccess();

        step.Name.Should().Be(name);
        step.IsMeeting.Should().Be(meeting);
        step.IsSignature.Should().Be(signature);
    }

    /// <summary>
    /// Create, an unknown name, is refused.
    /// </summary>
    [Fact]
    public void HandoverStep_UnknownName_IsRefused() =>
        HandoverStep.Create("Post").ShouldContainError(EnrollmentErrorCodes.InvalidDocument);
}
