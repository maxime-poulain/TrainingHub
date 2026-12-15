using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What the settlement of an enrollment may do to a session that has already begun.
/// </summary>
/// <remarks>
/// The settlement judges a session when its enrollment closes, which is no later than its first
/// occurrence starts (ADR 0121). It reaches a session under way only after an outage, and then the
/// decision is the business's, not the worker's: a session that has begun is finished rather than
/// cut short (ADR 0123). The rule asks the domain itself, because the decision lives there and
/// nowhere else — a structural rule could only check where it is written, not what it says.
/// </remarks>
public sealed class EnrollmentSettlementRules
{
    /// <summary>
    /// No session under way, is canceled for its minimum.
    /// </summary>
    [Fact]
    [ArchitectureRule("0123",
        "a session whose first occurrence has started is settled without being canceled for its minimum")]
    public void NoSessionUnderWay_IsCanceledForItsMinimum()
    {
        var (session, calendar) = Sessions.Published();
        var duringItsFirstOccurrence = session.Occurrences.Single().Schedule.StartsAt.AddHours(1);

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, duringItsFirstOccurrence)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published,
            "nobody enrolled and two were needed, yet its first occurrence has begun: it is finished, not cut short (ADR 0123)");
        session.EnrollmentSettled.Should().BeTrue("the session is judged once, even late");
    }
}
