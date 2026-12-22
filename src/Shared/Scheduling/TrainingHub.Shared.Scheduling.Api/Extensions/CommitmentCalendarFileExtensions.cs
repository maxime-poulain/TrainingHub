using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Api.Http;

namespace TrainingHub.Shared.Scheduling.Api.Extensions;

/// <summary>Registers the writer of the calendar file a member downloads.</summary>
public static class CommitmentCalendarFileExtensions
{
    /// <summary>Registers the writer both hosts answer <c>GET /PersonalCalendar/export</c> with (ADR 0201).</summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddCommitmentCalendarFile(this IServiceCollection services) =>
        services.AddTransient<CommitmentCalendarFile>();
}
