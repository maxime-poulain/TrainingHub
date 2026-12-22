using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>One class the organizer confirmed will be held in another place, and why.</summary>
/// <param name="TrainingSessionId">The published session.</param>
/// <param name="OccurrenceId">The class that moves.</param>
/// <param name="ExpectedStart">The start the organizer was shown when they confirmed.</param>
/// <param name="Place">The place it moves to.</param>
/// <param name="OnsiteCapacity">The seats of its room.</param>
/// <param name="Reason">Why, for the organizers alone.</param>
public sealed record ChangeOccurrenceVenueRequest(
    Guid TrainingSessionId, Guid OccurrenceId, DateTimeOffset ExpectedStart,
    TrainingLocationParts Place, int OnsiteCapacity, string Reason);

/// <summary>
/// Moves one occurrence of a published session to another place, with the journeys of its trainer
/// and the booking of a managed room in one save, whichever stack asks (ADR 0195).
/// </summary>
public sealed class OccurrenceVenueChange(
    ITrainingSessionRepository sessions,
    ITrainerCalendarRepository calendars,
    ICurrentUserService caller,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>
    /// Moves the occurrence the caller was shown. The administration endpoint alone can act on
    /// another trainer's session.
    /// </summary>
    /// <param name="request">The class, the start that was confirmed, the new place and the reason.</param>
    /// <param name="administration">Whether the administration asks.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>
    /// Success, or a refusal that leaves the previous booking alone: no such session or occurrence
    /// for this caller, an occurrence that changed since it was read, a room already booked, or the
    /// refusal of the session or of its trainer's calendar.
    /// </returns>
    public async Task<Result> ChangeAsync(ChangeOccurrenceVenueRequest request, bool administration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.TrainingSessionId == Guid.Empty || request.OccurrenceId == Guid.Empty || request.ExpectedStart == default)
        {
            return Missing();
        }

        var session = await sessions.GetPublishedAsync(TrainingSessionId.Create(request.TrainingSessionId), cancellationToken);
        if (session is null || (!administration && session.TrainerId.Value != caller.TrainerId))
        {
            return Missing();
        }

        var occurrence = session.Occurrences.SingleOrDefault(item => item.Id.Value == request.OccurrenceId);
        if (occurrence is null)
        {
            return Missing();
        }

        if (occurrence.Schedule.StartsAt != request.ExpectedStart)
        {
            return Changed();
        }

        return await DeliveryConfigurationFactory.CreateVenue(request.Place, request.OnsiteCapacity).MatchAsync(
            async venue => await VenueChangeReason.Create(request.Reason).MatchAsync(
                async reason => await MoveAsync(session, occurrence, venue, reason, cancellationToken),
                Result.FailureAsync),
            Result.FailureAsync);
    }

    private async Task<Result> MoveAsync(TrainingSession session, TrainingOccurrence occurrence,
        OccurrenceVenue venue, VenueChangeReason reason, CancellationToken cancellationToken)
    {
        if (venue.Location.RoomCode is not { } room)
        {
            return await SaveAsync(session, occurrence, venue, reason, cancellationToken);
        }

        // Competing bookings are read after the lock, which is held until this one is visible.
        await using var reservation = await sessions.LockRoomAsync(room, cancellationToken);
        var availableResult = await RoomReservation.CheckAsync(sessions, session, room, [occurrence.Schedule], cancellationToken);
        return await availableResult.MatchAsync(async () =>
        {
            var savedResult = await SaveAsync(session, occurrence, venue, reason, cancellationToken);
            return await savedResult.MatchAsync(async () =>
            {
                await reservation.CommitAsync(cancellationToken);
                return Result.Success();
            }, Result.FailureAsync);
        }, Result.FailureAsync);
    }

    private async Task<Result> SaveAsync(TrainingSession session, TrainingOccurrence occurrence,
        OccurrenceVenue venue, VenueChangeReason reason, CancellationToken cancellationToken)
    {
        // A trainer without a stored calendar holds no hours, so nothing of theirs changes.
        var teacher = occurrence.ReplacementTrainerId ?? session.TrainerId;
        var stored = await calendars.GetByTrainerIdAsync(teacher, cancellationToken);

        var result = TrainingSessionPlanningDomainService.ChangeVenue(session, stored ?? TrainerCalendar.OpenFor(teacher),
            occurrence.Id, venue, reason, UserId.Create(caller.UserId), clock.GetUtcNow());

        return await result.MatchAsync(async () =>
        {
            if (stored is not null)
            {
                calendars.Update(stored);
            }

            sessions.Update(session);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (ConcurrencyConflictException)
            {
                return Changed();
            }
        }, Result.FailureAsync);
    }

    private static Result Missing() => Result.Failure(ErrorCodes.NotFound, "Class not found.");

    private static Result Changed() => Result.Failure(ErrorCodes.ConcurrencyConflict,
        "This class changed since it was read. Read it again before moving it.");
}
