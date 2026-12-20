using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainerCalendarServices;

/// <summary>A period entered by the trainer in Brussels time.</summary>
public sealed record UnavailabilityRequest(DateOnly StartDay, TimeOnly StartsAt, DateOnly EndDay, TimeOnly EndsAt);

/// <summary>The caller's private calendar.</summary>
public interface ITrainerCalendarApplicationService
{
    /// <summary>Reads the trainer's declarations and occurrences to reschedule.</summary>
    Task<TrainerCalendarDto> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Blocks new bookings during the interval.</summary>
    Task<Result<Guid>> CreateUnavailabilityAsync(
        UnavailabilityRequest request, byte[] expectedVersion, CancellationToken cancellationToken = default);

    /// <summary>Changes one interval.</summary>
    Task<Result> ChangeUnavailabilityAsync(
        Guid id, UnavailabilityRequest request, byte[] expectedVersion, CancellationToken cancellationToken = default);

    /// <summary>Removes one declaration.</summary>
    Task<Result> RemoveUnavailabilityAsync(Guid id, byte[] expectedVersion, CancellationToken cancellationToken = default);
}
