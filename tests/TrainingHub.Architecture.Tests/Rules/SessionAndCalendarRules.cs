using System.Reflection;
using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// A training session and its trainer's calendar change together, through one domain service, or
/// not at all.
/// </summary>
/// <remarks>
/// Each aggregate guards a rule the other cannot see: the session, its own occurrences; the
/// calendar, every commitment of one trainer. A change that concerns both was first written in the
/// application layer, once per stack, as two public calls a caller could make in the wrong order or
/// make only one of. ADR 0117 moves it into <see cref="TrainingSessionPlanningDomainService"/> and
/// makes the aggregates' halves internal. These rules keep the halves out of reach: the day one of
/// them is public again, a caller can change one aggregate without the other and the build says
/// nothing.
/// </remarks>
public sealed class SessionAndCalendarRules
{
    private const BindingFlags PublicMembers =
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>Both write paths submit the whole selection through the shared transaction.</summary>
    [Fact]
    [ArchitectureRule("0175", "accept or refuse the entire selection in one transaction")]
    public void BothStacks_ConfirmTheEntireSelectionThroughOneDomainOperation()
    {
        var callers = CompiledCalls.To(Solution.Backend, nameof(TrainingSessionPlanningDomainService),
            nameof(TrainingSessionPlanningDomainService.AddOccurrences));
        var transactions = CompiledCalls.To(Solution.Backend, nameof(OwnTrainingSessionChange),
            nameof(OwnTrainingSessionChange.DecideWithTheCalendarAsync));

        callers.Select(caller => $"{caller.Owner.Split('.')[^1]}.{caller.Name}")
            .Should().BeEquivalentTo(
                ["TrainingSessionApplicationService.AddOccurrencesAsync", "AddTrainingOccurrencesCommandHandler.Handle"],
                "each stack submits the selection to the same domain decision (ADR 0175)");
        callers.Except(transactions).Should().BeEmpty(
            "both decisions must use the shared ownership and calendar transaction (ADR 0175)");
    }

    /// <summary>
    /// The trainer's calendar, changes only through the planning service.
    /// </summary>
    /// <remarks>
    /// A calendar is opened alone and read by anyone; every commitment it holds belongs to an
    /// occurrence of a session, so no commitment is taken, moved or freed except beside the
    /// occurrence it answers to.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0117",
        "the aggregates' behaviors become internal, so the service is the only public path")]
    public void TheTrainersCalendar_ChangesOnlyThroughThePlanningService() =>
        typeof(TrainerCalendar)
            .GetMethods(PublicMembers)
            .Where(method => !method.IsSpecialName)
            .Selected("public method of TrainerCalendar")
            .Where(method => !(method.IsStatic && method.ReturnType == typeof(TrainerCalendar)))
            .Select(method =>
                $"TrainerCalendar.{method.Name} is public. A commitment answers to an occurrence of " +
                "a session, so the calendar changes only beside it, through " +
                "TrainingSessionPlanningDomainService (ADR 0117)")
            .ShouldHold();

    /// <summary>
    /// Every change the planning service makes, is made by nothing else.
    /// </summary>
    /// <remarks>
    /// Read from the service rather than from a list: each of its methods takes the session and its
    /// trainer's calendar, in that order, and the session publishes no method of the same name, so
    /// a behavior the service grows is closed to callers the moment it is written.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0117",
        "a change that concerns a training session and its trainer's calendar is made through TrainingSessionPlanningDomainService, and through nothing else")]
    public void EveryChangeThePlanningServiceMakes_IsMadeByNothingElse() =>
        typeof(TrainingSessionPlanningDomainService)
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Selected("public method of TrainingSessionPlanningDomainService")
            .SelectMany(method =>
            {
                var violations = new List<string>();
                var parameters = method.GetParameters();

                if (parameters.Length < 2
                    || parameters[0].ParameterType != typeof(TrainingSession)
                    || parameters[1].ParameterType != typeof(TrainerCalendar))
                {
                    violations.Add($"TrainingSessionPlanningDomainService.{method.Name} does not take " +
                        "a TrainingSession and a TrainerCalendar, in that order. The service changes " +
                        "the two together, and its signature says which two (ADR 0117)");
                }

                if (typeof(TrainingSession).GetMethods(PublicMembers).Any(behavior => behavior.Name == method.Name))
                {
                    violations.Add($"TrainingSession.{method.Name} is public. The planning service " +
                        "changes the trainer's calendar beside it; called alone, it changes the session " +
                        "and leaves the calendar behind (ADR 0117)");
                }

                return violations;
            })
            .ShouldHold();
}
