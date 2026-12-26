using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.FeedbackRightAggregate;

/// <summary>
/// The warnings that count for ninety days, and the suspension the third one starts (ADR 0225).
/// </summary>
public sealed class FeedbackRightTests
{
    private static readonly DateTimeOffset January = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2027, 2, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset March = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset April = new(2027, 4, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset MidApril = new(2027, 4, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset May30 = new(2027, 5, 30, 10, 0, 0, TimeSpan.Zero);
    private readonly UserId _ana = UserId.Generate();

    /// <summary>
    /// AC-ENR-120. A warning that ends at the very instant of a removal no longer counts, so this removal is the second
    /// warning and suspends nothing.
    /// </summary>
    [Fact]
    public void Warn_AtTheExactEndOfTheFirstWarning_SuspendsNothing()
    {
        var right = Surveys.Warned(_ana, January, February);

        right.Warn(Surveys.Removed(_ana, April)).ShouldBeSuccess();

        FeedbackRight.ActiveWarnings(right, April).Select(warning => warning.DecidedAt).Should().Equal(February, April);
        FeedbackRight.SuspendedUntil(right, April).Should().BeNull();
    }

    /// <summary>AC-ENR-120. One tick earlier the first warning still counts, and the removal suspends.</summary>
    [Fact]
    public void Warn_JustBeforeTheEndOfTheFirstWarning_Suspends()
    {
        var right = Surveys.Warned(_ana, January, February);

        right.Warn(Surveys.Removed(_ana, April.AddTicks(-1))).ShouldBeSuccess();

        FeedbackRight.SuspendedUntil(right, April).Should().Be(April.AddTicks(-1).AddDays(90));
    }

    /// <summary>
    /// AC-ENR-100. The third active warning suspends until ninety times twenty-four hours later. An earlier one that ends
    /// meanwhile no longer counts and shortens nothing.
    /// </summary>
    [Fact]
    public void Warn_AThirdTime_SuspendsForNinetyDays_WhateverEndsMeanwhile()
    {
        var right = Surveys.Warned(_ana, January, February);
        FeedbackRight.SuspendedUntil(right, March).Should().BeNull();

        right.Warn(Surveys.Removed(_ana, March)).ShouldBeSuccess();

        FeedbackRight.ActiveWarnings(right, March.AddMinutes(1))
            .Select(warning => (warning.DecidedAt, warning.EndsAt, warning.Ground)).Should().Equal(
                (January, April, ReportGround.Insulting),
                (February, February.AddDays(90), ReportGround.Insulting),
                (March, May30, ReportGround.Insulting));
        FeedbackRight.ActiveWarnings(right, April.AddSeconds(-1)).Should().HaveCount(3);
        FeedbackRight.ActiveWarnings(right, April).Should().HaveCount(2);
        FeedbackRight.SuspendedUntil(right, March).Should().Be(May30);
        FeedbackRight.SuspendedUntil(right, April).Should().Be(May30);
        FeedbackRight.SuspendedUntil(right, May30.AddTicks(-1)).Should().Be(May30);
        FeedbackRight.SuspendedUntil(right, May30).Should().BeNull();
    }

    /// <summary>
    /// AC-ENR-121. A removal during the suspension gives no warning, then or later. One at its exact end gives the first
    /// warning of a new series.
    /// </summary>
    [Fact]
    public void Warn_DuringASuspension_CostsNothingMore()
    {
        var right = Surveys.Warned(_ana, January, February, March);

        right.Warn(Surveys.Removed(_ana, MidApril)).ShouldBeSuccess();

        FeedbackRight.ActiveWarnings(right, MidApril).Select(warning => warning.DecidedAt).Should().Equal(February, March);
        FeedbackRight.SuspendedUntil(right, MidApril).Should().Be(May30);
        FeedbackRight.ActiveWarnings(right, May30).Should().BeEmpty();
        FeedbackRight.IsClear(right, May30).Should().BeTrue();

        right.Warn(Surveys.Removed(_ana, May30)).ShouldBeSuccess();

        FeedbackRight.ActiveWarnings(right, May30).Should().ContainSingle()
            .Which.EndsAt.Should().Be(new DateTimeOffset(2027, 8, 28, 10, 0, 0, TimeSpan.Zero));
        FeedbackRight.SuspendedUntil(right, May30).Should().BeNull();
    }

    /// <summary>ENR-118. Nobody warned a member without anything stored about them.</summary>
    [Fact]
    public void AMemberNobodyWarned_HasNothingAgainstThem()
    {
        FeedbackRight.ActiveWarnings(null, January).Should().BeEmpty();
        FeedbackRight.SuspendedUntil(null, January).Should().BeNull();
    }

    /// <summary>The answer of somebody else is a mistake of the caller, never a warning.</summary>
    [Fact]
    public void Warn_ForTheAnswerOfSomebodyElse_Throws()
    {
        var right = Surveys.Warned(_ana, January);

        var act = () => right.Warn(Surveys.Removed(UserId.Generate(), February));

        act.Should().Throw<ArgumentException>();
        FeedbackRight.ActiveWarnings(right, February).Should().ContainSingle();
    }

    /// <summary>
    /// RET-07. A cleanup erases what has ended and leaves what still counts. Nothing is left to keep once all of it has.
    /// </summary>
    [Fact]
    public void EraseEnded_KeepsWhatStillCounts()
    {
        var right = Surveys.Warned(_ana, January, February, March);
        FeedbackRight.HoldsWhatEnded(right, April.AddTicks(-1)).Should().BeFalse();
        FeedbackRight.HoldsWhatEnded(right, April).Should().BeTrue();

        right.EraseEnded(April).ShouldBeSuccess();

        FeedbackRight.HoldsWhatEnded(right, April).Should().BeFalse();
        FeedbackRight.IsClear(right, April).Should().BeFalse();
        FeedbackRight.ActiveWarnings(right, March).Select(warning => warning.DecidedAt).Should().Equal(
            [February, March], "the first one is gone, even for a read of the past");
        FeedbackRight.SuspendedUntil(right, April).Should().Be(May30);

        right.EraseEnded(May30).ShouldBeSuccess();
        FeedbackRight.SuspendedUntil(right, March).Should().BeNull("the suspension is erased with the last warning");
        FeedbackRight.IsClear(right, March).Should().BeTrue();
    }

    /// <summary>ENR-119. A removal may count for as long as a warning does, its last instant excluded.</summary>
    [Fact]
    public void MayCount_StopsAtTheExactEndOfTheWarning()
    {
        var removed = Surveys.Removed(_ana, January);

        FeedbackRight.MayCount(removed, January).Should().BeTrue();
        FeedbackRight.MayCount(removed, January.AddDays(90).AddTicks(-1)).Should().BeTrue();
        FeedbackRight.MayCount(removed, January.AddDays(90)).Should().BeFalse();
    }

    /// <summary>
    /// AC-ENR-122. A suspended member gives no answer, not even stars alone. The right comes back at the exact end, without
    /// anybody doing anything.
    /// </summary>
    [Fact]
    public void Give_DuringASuspension_IsRefused_StarsIncluded()
    {
        var right = Surveys.Warned(_ana, January, February, March);
        var (survey, enrollment, sheets) = Surveys.Invited(_ana, May30.AddDays(-5));

        FeedbackAnswer.Give(survey, enrollment, sheets, Surveys.Review(5), Surveys.Review(4), [], right, May30.AddSeconds(-1))
            .ShouldContainError(FeedbackAnswerErrorCodes.Suspended);

        FeedbackAnswer.Give(survey, enrollment, sheets, Surveys.Review(5, "Fine."), Surveys.Review(4), [], right, May30)
            .ShouldBeSuccess().TrainerReview.Comment.Should().Be("Fine.");
    }

    /// <summary>
    /// ENR-118. An answer given before does not change during a suspension, neither its stars nor its comments.
    /// </summary>
    [Fact]
    public void Change_DuringASuspension_IsRefused_AndLeavesTheAnswer()
    {
        var right = Surveys.Warned(_ana, January, February, March);
        var (survey, enrollment, sheets) = Surveys.Invited(_ana, March.AddDays(-1));
        var answer = Surveys.Answered(survey, enrollment, sheets, March.AddHours(-1), 1, 2, "Too fast.");

        answer.Change(survey, Surveys.Review(5, "Too fast."), Surveys.Review(2), right, March)
            .ShouldContainError(FeedbackAnswerErrorCodes.Suspended);
        answer.Change(survey, Surveys.Review(1), Surveys.Review(2), right, March)
            .ShouldContainError(FeedbackAnswerErrorCodes.Suspended);

        answer.TrainerReview.Should().Be(Surveys.Review(1, "Too fast."));
        answer.TrainingReview.Should().Be(Surveys.Review(2));
    }

    /// <summary>A survey that is closed says so first, whether or not the member is suspended.</summary>
    [Fact]
    public void Give_AfterTheClose_NamesTheClosedSurvey()
    {
        var right = Surveys.Warned(_ana, January, February, March);
        var (survey, enrollment, sheets) = Surveys.Invited(_ana, March);

        FeedbackAnswer.Give(survey, enrollment, sheets, Surveys.Review(5), Surveys.Review(4), [], right, May30.AddDays(-1))
            .ShouldContainError(FeedbackSurveyErrorCodes.Closed);
    }
}
