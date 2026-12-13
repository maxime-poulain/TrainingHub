using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Extensions;

/// <summary>
/// Registers what the application layer of the CQRS Scheduling is made of.
/// </summary>
/// <remarks>
/// A layer registers its own services and no other layer's (ADR 0111): the validators are declared
/// in this project beside their commands, so this is where they are registered. The handlers are
/// not registered here, and not by choice: the mediator's source generator runs in the host and
/// registers them from the assemblies its own call lists (ADR 0110).
/// </remarks>
public static class SchedulingApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the validators of Scheduling's commands and queries.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddSchedulingApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddValidatorsFromAssembly(typeof(CreateTrainingSessionCommandValidator).Assembly);

        return services;
    }
}
