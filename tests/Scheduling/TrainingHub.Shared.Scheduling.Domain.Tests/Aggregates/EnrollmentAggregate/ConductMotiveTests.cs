using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>The trainer chooses from the same closed list for refusals and evaluations.</summary>
public sealed class ConductMotiveTests
{
    /// <summary>A named concern stands alone in a refusal and can accompany other concerns on a sheet.</summary>
    [Theory]
    [InlineData("NotActive")]
    [InlineData("NotProactive")]
    [InlineData("DisturbsOthers")]
    [InlineData("ArrivesLate")]
    [InlineData("RepeatedAbsences")]
    [InlineData("DisrespectfulBehavior")]
    public void Create_KnownMotive_NeedsNoExplanation(string name)
    {
        var motive = ConductMotive.Create(name, null).ShouldBeSuccess();

        motive.Name.Should().Be(name);
        motive.Explanation.Should().BeNull();
        ConductMotive.Create(name, "A private note").ShouldContainError(EnrollmentErrorCodes.InvalidExplanation);
        var evaluation = OccurrenceEvaluation.Create(EnrollmentId.Generate(), 8, "Observation",
            [name, "Other"], Moments.Now).ShouldBeSuccess();
        evaluation.Motives.Should().HaveCount(2).And.Contain(name).And.Contain("Other");
    }

    /// <summary>A missing or unknown choice cannot become a free-form reason.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("other")]
    [InlineData("Unknown")]
    public void Create_MissingOrUnknownMotive_IsRefused(string? name)
        => ConductMotive.Create(name, "A private note").ShouldContainError(EnrollmentErrorCodes.InvalidMotive);

    /// <summary>Other requires a nonblank explanation within the allowed length.</summary>
    [Fact]
    public void Create_Other_RejectsMissingAndOversizedExplanations()
    {
        ConductMotive.Create("Other", null).ShouldContainError(EnrollmentErrorCodes.InvalidExplanation);
        ConductMotive.Create("Other", " \t ").ShouldContainError(EnrollmentErrorCodes.InvalidExplanation);
        ConductMotive.Create("Other", new string('a', 501)).ShouldContainError(EnrollmentErrorCodes.InvalidExplanation);
    }

    /// <summary>The explanation is part of the motive and its surrounding spaces are not.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void Create_Other_TrimsBeforeCheckingLengthAndComparing(int length)
    {
        var note = new string('a', length);
        var motive = ConductMotive.Create("Other", $" {note} ").ShouldBeSuccess();

        motive.Name.Should().Be("Other");
        motive.Explanation.Should().Be(note);
        motive.Should().Be(ConductMotive.Create("Other", note).ShouldBeSuccess());
        motive.Should().NotBe(ConductMotive.Create("Other", "b").ShouldBeSuccess());
    }
}
