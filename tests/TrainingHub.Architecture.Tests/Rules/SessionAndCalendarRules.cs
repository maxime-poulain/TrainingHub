using System.Reflection;
using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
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
    /// <summary>Both hosts use the same eligibility, calendar and concurrency guards.</summary>
    [Fact]
    [ArchitectureRule("0183", "apply the colleague's answer through one Scheduling change")]
    public void BothStacks_AnswerInvitationsThroughOneSchedulingChange()
    {
        var answers = CompiledCalls.To(Solution.Backend, nameof(TrainerReplacementChange),
            nameof(TrainerReplacementChange.AnswerAsync));
        answers.Select(caller => $"{caller.Owner.Split('.')[^1]}.{caller.Name}")
            .Should().BeEquivalentTo(["TrainerReplacementApplicationService.AnswerAsync", "AnswerTrainerReplacementCommandHandler.Handle"]);
        CompiledCalls.To(Solution.Backend, nameof(TrainingSessionPlanningDomainService),
                nameof(TrainingSessionPlanningDomainService.AnswerReplacement))
            .Should().ContainSingle().Which.Owner.Should().Be(typeof(TrainerReplacementChange).FullName);
    }

    /// <summary>Only the decisions that know who agreed assign a class, and its return has one way in from both stacks.</summary>
    [Fact]
    [ArchitectureRule("0212", "goes back to its trainer only with that colleague's consent")]
    public void AClass_ChangesHandsOnlyInTheRecordedDecisions()
    {
        // Each names why it may: consent, no colleague left, or an earlier request that no longer counts.
        string[] decisions =
        [
            "TakeBackAbsence", "RequestReturn", "AnswerReturn", "GiveUpClass", "KeepClassesWithTheirColleagues",
            "AnswerReplacement", "WithdrawSubstitute", "EndTheSearchForAColleague", "ChangeOccurrenceSchedule", "RescheduleOccurrence"
        ];

        CompiledCalls.To(Solution.Backend, nameof(TrainingOccurrence), "AssignTo")
            .Select(caller => $"{caller.Owner.Split('.')[^1]}.{caller.Name}")
            .Should().BeEquivalentTo(decisions.Select(decision => $"{nameof(TrainingSession)}.{decision}"),
                "a class a colleague agreed to teach goes back only with their consent (ADR 0212)");
        CompiledCalls.To(Solution.Backend, nameof(TrainingSession), nameof(TrainingSessionPlanningDomainService.AnswerReturn))
            .Should().ContainSingle().Which.Owner.Should().Be(typeof(TrainingSessionPlanningDomainService).FullName);
        CompiledCalls.To(Solution.Backend, nameof(TrainingSessionPlanningDomainService),
                nameof(TrainingSessionPlanningDomainService.AnswerReturn))
            .Should().ContainSingle().Which.Owner.Should().Be(typeof(TrainerReplacementChange).FullName);
    }

    /// <summary>Asking somebody else stops at a held class, and giving one up has one way in from both stacks.</summary>
    /// <remarks>
    /// A class awaits cover again only where a decision says so. Two of them ask somebody else, so they first check
    /// that no colleague holds the class. The two others are the colleague's own: they were withdrawn, or gave it up.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0214",
        "While a colleague who agreed to teach a class holds it, nobody else is asked to teach it, and only that colleague can give it up")]
    public void AHeldClass_IsReopenedOnlyInTheRecordedDecisions()
    {
        string[] askSomebodyElse = ["TrainingSession.RequestReplacement", "TrainingSession.ProposeReplacement"];

        CallersOf(nameof(TrainingOccurrence), "RequestReplacement").Should().BeEquivalentTo(
            [.. askSomebodyElse, "TrainingSession.WithdrawSubstitute", "TrainingSession.GiveUpClass"],
            "a class a colleague holds awaits cover again only once they were withdrawn or gave it up (ADR 0214)");
        CallersOf(nameof(TrainingSession), "EnsureNoColleagueHolds").Should().BeEquivalentTo(askSomebodyElse,
            "a report and a proposal are both refused while a colleague holds the class (ADR 0214)");

        CallersOf(nameof(TrainingSession), nameof(TrainingSessionPlanningDomainService.GiveUpClass))
            .Should().Equal(["TrainingSessionPlanningDomainService.GiveUpClass"],
                "the class and the colleague's time are given up together (ADR 0214)");
        CallersOf(nameof(TrainingSessionPlanningDomainService), nameof(TrainingSessionPlanningDomainService.GiveUpClass))
            .Should().Equal(["TrainerReplacementChange.GiveUpAsync"],
                "one change finds the caller's own class before it gives it up (ADR 0214)");
        CallersOf(nameof(TrainerReplacementChange), nameof(TrainerReplacementChange.GiveUpAsync)).Should().BeEquivalentTo(
            ["TrainerReplacementApplicationService.GiveUpAsync", "GiveUpClassCommandHandler.Handle"],
            "both stacks give a class up through the same change (ADR 0214)");

        static IEnumerable<string> CallersOf(string type, string method) => CompiledCalls.To(Solution.Backend, type, method)
            .Select(caller => $"{caller.Owner.Split('.')[^1]}.{caller.Name}");
    }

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
    /// Commitments change only through the planning service. A private declaration stands alone.
    /// </summary>
    /// <remarks>
    /// A calendar is opened alone and read by anyone; every commitment it holds belongs to an
    /// occurrence of a session, so no commitment is taken, moved or freed except beside the
    /// occurrence it answers to.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0117",
        "the aggregates' behaviors become internal, so the service is the only public path")]
    [ArchitectureRule("0176", "the trainer's calendar check travel and own the intervals when the trainer is unavailable")]
    [ArchitectureRule("0178", "Commitments change with the session. A declaration changes the calendar alone.")]
    public void TheTrainersCalendar_ChangesOnlyThroughThePlanningService() =>
        typeof(TrainerCalendar)
            .GetMethods(PublicMembers)
            .Where(method => !method.IsSpecialName)
            .Selected("public method of TrainerCalendar")
            .Where(method => !CanStandAlone(method))
            .Select(method =>
                $"TrainerCalendar.{method.Name} is public. A commitment answers to an occurrence of " +
                "a session, so the calendar changes only beside it, through " +
                "TrainingSessionPlanningDomainService (ADR 0117)")
            .ShouldHold();

    private static bool CanStandAlone(MethodInfo method)
    {
        var parameters = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
        if (method.IsStatic)
        {
            return method.Name == nameof(TrainerCalendar.OpenFor)
                && method.ReturnType == typeof(TrainerCalendar)
                && parameters.SequenceEqual([typeof(TrainerId)]);
        }

        return method.ReturnType == typeof(Result) && method.Name switch
        {
            nameof(TrainerCalendar.DeclareUnavailability) or nameof(TrainerCalendar.ChangeUnavailability)
                => parameters.SequenceEqual([typeof(Unavailability), typeof(DateTimeOffset)]),
            nameof(TrainerCalendar.RemoveUnavailability)
                => parameters.SequenceEqual([typeof(UnavailabilityId), typeof(DateTimeOffset)]),
            nameof(TrainerCalendar.EraseUnavailabilities) => parameters.Length == 0,
            _ => false
        };
    }

    /// <summary>The two checks that need a session's delivery must stay behind the planning service.</summary>
    [Fact]
    [ArchitectureRule("0178", "Commitments change with the session. A declaration changes the calendar alone.")]
    public void DeliveryAndPublication_RequireTheCalendar()
    {
        foreach (var name in new[]
                 {
                     nameof(TrainingSessionPlanningDomainService.ChangeDelivery),
                     nameof(TrainingSessionPlanningDomainService.PublishAsync)
                 })
        {
            typeof(TrainingSessionPlanningDomainService).GetMethods(PublicMembers)
                .Should().Contain(method => method.Name == name && method.IsStatic);
            typeof(TrainingSession).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                .Should().Contain(method => method.Name == name && method.IsAssembly);
        }
    }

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
