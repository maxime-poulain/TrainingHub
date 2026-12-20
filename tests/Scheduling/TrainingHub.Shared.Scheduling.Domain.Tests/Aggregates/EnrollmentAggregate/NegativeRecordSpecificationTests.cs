using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>One decision per eligible history entry, regardless of how many reasons apply.</summary>
public sealed class NegativeRecordSpecificationTests
{
    private readonly NegativeRecordSpecification _rule = new();

    /// <summary>A refusal qualifies without a score. A missing grade alone never does.</summary>
    [Fact]
    public void ARefusalQualifiesWithoutAGrade()
    {
        var motive = ConductMotive.Create("ArrivesLate", null).ShouldBeSuccess();
        _rule.IsSatisfiedBy(new Entry(Refusal: motive)).Should().BeTrue();
        _rule.IsSatisfiedBy(new Entry()).Should().BeFalse();
    }

    /// <summary>Three is outside the threshold. A conduct motive qualifies at any score.</summary>
    [Theory]
    [InlineData(0, false, true)]
    [InlineData(2, false, true)]
    [InlineData(3, false, false)]
    [InlineData(4, false, false)]
    [InlineData(10, true, true)]
    [InlineData(2, true, true)]
    public void AGradeBelowThreeOrAMotiveQualifies(int score, bool withMotive, bool expected)
    {
        var revision = OccurrenceEvaluation.Create(EnrollmentId.Generate(), score, "Explanation",
            withMotive ? ["NotActive"] : [], Moments.Now).ShouldBeSuccess();

        _rule.IsSatisfiedBy(new Entry(revision, revision)).Should().Be(expected);
    }

    /// <summary>Changes cannot add a warning after enrollment or keep a corrected grade in it.</summary>
    [Fact]
    public void AnEvaluationMustQualifyAtEnrollmentAndAtDelivery()
    {
        var id = EnrollmentId.Generate();
        var low = OccurrenceEvaluation.Create(id, 1, "Review", [], Moments.Now).ShouldBeSuccess();
        var high = OccurrenceEvaluation.Create(id, 9, null, [], Moments.Now).ShouldBeSuccess();

        _rule.IsSatisfiedBy(new Entry(low, high)).Should().BeFalse();
        _rule.IsSatisfiedBy(new Entry(high, low)).Should().BeFalse();
        _rule.IsSatisfiedBy(new Entry(low, null)).Should().BeFalse();
        _rule.IsSatisfiedBy(new Entry(null, low)).Should().BeFalse();
    }

    private sealed record Entry(
        OccurrenceEvaluation? EvaluationAtEnrollment = null,
        OccurrenceEvaluation? Evaluation = null,
        ConductMotive? Refusal = null,
        bool IsExclusion = false) : IAssessmentForAlert;
}
