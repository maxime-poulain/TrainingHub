using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Factories;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// When the price a training suggests reaches a session.
/// </summary>
/// <remarks>
/// A new session starts from the price its training suggests, and keeps its own from then on
/// (ADR 0125). What would break that is a second reader: a use case that asked the Catalog again
/// when the session changes would make it follow the training's price, which ADR 0124 refused.
/// </remarks>
public sealed class IndicativePriceRules
{
    /// <summary>
    /// The suggested price, is asked only when a session is created.
    /// </summary>
    /// <remarks>
    /// Three ends, read off the compiled bodies (<see cref="CompiledCalls"/>): the port is asked by
    /// <see cref="StartingPriceFactory"/> alone; that factory is called by the two creation use cases
    /// alone; and both of them call it, or a stack would create its sessions without the suggestion.
    /// The question is answered by the Catalog alone, which ADR 0116's rules already hold.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0125", "a training may suggest a price; a new session starts from it and keeps its own from then on")]
    public void TheSuggestedPrice_IsAskedOnlyWhenASessionIsCreated()
    {
        var factory = typeof(StartingPriceFactory).FullName;
        string[] creations =
        [
            $"{typeof(TrainingSessionApplicationService).FullName}.{nameof(TrainingSessionApplicationService.CreateAsync)}",
            $"{typeof(CreateTrainingSessionCommandHandler).FullName}.{nameof(CreateTrainingSessionCommandHandler.Handle)}"
        ];

        var askedElsewhere = CompiledCalls
            .To(Solution.Backend, nameof(ITrainingIndicativePriceQuery), nameof(ITrainingIndicativePriceQuery.FindIndicativePriceAsync))
            .Where(caller => caller.Owner != factory)
            .Select(caller =>
                $"{caller.Owner}.{caller.Name} asks the Catalog for the price a training suggests. Only " +
                $"{nameof(StartingPriceFactory)} asks it, for a session being created (ADR 0125)");

        var callers = CompiledCalls
            .To(Solution.Backend, nameof(StartingPriceFactory), nameof(StartingPriceFactory.FromTheTrainingAsync))
            .Select(caller => $"{caller.Owner}.{caller.Name}")
            .ToArray();

        var startedOutsideACreation = callers
            .Except(creations)
            .Select(caller =>
                $"{caller} starts a price from the training's suggestion outside a session's creation. Once " +
                "created, a session keeps its own price, whatever its training suggests (ADR 0125)");

        var createdWithoutIt = creations
            .Except(callers)
            .Select(creation =>
                $"{creation} creates a session without starting from the price its training suggests, so one " +
                "stack would price its drafts differently from the other (ADR 0125)");

        askedElsewhere.Concat(startedOutsideACreation).Concat(createdWithoutIt).ShouldHold();
    }
}
