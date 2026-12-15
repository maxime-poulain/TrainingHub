using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Whose session it is, decided in one place for every use case of either stack.
/// </summary>
/// <remarks>
/// A session is read by nobody but its trainer, so somebody else's is answered as not found rather
/// than forbidden, and that answer is given by the use case rather than by a policy at the
/// boundary (ADR 0122). What keeps it true is that no use case can reach a session by its
/// identifier except through <see cref="OwnTrainingSessionChange.FindOwnAsync"/>.
/// </remarks>
public sealed class SessionOwnershipRules
{
    /// <summary>
    /// No code loads a session by its identifier past the ownership guard.
    /// </summary>
    /// <remarks>
    /// Read off the compiled method bodies (<see cref="CompiledCalls"/>), because the question is a
    /// call rather than a dependency: every use case depends on <see cref="ITrainingSessionRepository"/>,
    /// to hand it to the guard.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0122",
        "every use case that addresses a session by its identifier finds it through one guard, which answers somebody else's as not found")]
    public void NoUseCase_LoadsASessionPastTheOwnershipGuard()
    {
        var guard = typeof(OwnTrainingSessionChange).FullName;
        var lookup = nameof(ITrainingSessionRepository.GetByIdAsync);

        var callers = CompiledCalls.To(Solution.Backend, nameof(ITrainingSessionRepository), lookup);

        callers.Should().NotBeEmpty("the guard itself loads sessions; a rule that finds no caller at all checks nothing");

        callers
            .Where(caller => caller.Owner != guard)
            .Select(caller =>
                $"{caller.Owner}.{caller.Name} loads a session by its identifier itself. Find it through " +
                $"{nameof(OwnTrainingSessionChange)}.{nameof(OwnTrainingSessionChange.FindOwnAsync)} or one of its " +
                "changes, which answer somebody else's session as not found (ADR 0122)")
            .ShouldHold();
    }
}
