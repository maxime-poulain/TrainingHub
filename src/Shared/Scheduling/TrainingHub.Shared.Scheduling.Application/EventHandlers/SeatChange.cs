using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// What a fact about a seat taken or given back carries of its session, read as the change left it.
/// </summary>
/// <remarks>
/// The enrollment's events name the session and nothing more (ADR 0136). Its training, its trainer,
/// its first day and its seats are read here, inside the save that changed the seat, from the
/// session this unit of work holds, so the count is the one the change produced.
/// </remarks>
/// <param name="TrainingId">The training the session is planned for.</param>
/// <param name="TrainerId">The trainer who delivers it.</param>
/// <param name="SeatsTaken">
/// How many seats of the kind are taken on the day that has most of them: the room is counted day
/// by day (ADR 0142).
/// </param>
/// <param name="Seats">
/// How many seats the room offers, or <see langword="null"/> for a remote seat, which no capacity
/// bounds.
/// </param>
/// <param name="StartsAt">When its first day begins.</param>
internal sealed record SeatChange(Guid TrainingId, Guid TrainerId, int SeatsTaken, int? Seats, DateTimeOffset StartsAt)
{
    /// <summary>
    /// Reads the session a seat was taken in or given back to.
    /// </summary>
    /// <param name="sessionRepository">The sessions' repository, in the unit of work being saved.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="seat">The kind of seat that changed.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>What the fact carries of the session.</returns>
    /// <exception cref="InvalidOperationException">The session is not published: a seat cannot have changed in it.</exception>
    internal static async Task<SeatChange> ReadAsync(
        ITrainingSessionRepository sessionRepository,
        TrainingSessionId trainingSessionId,
        DeliveryChoice seat,
        CancellationToken cancellationToken)
    {
        var session = await sessionRepository.GetPublishedAsync(trainingSessionId, cancellationToken)
                      ?? throw new InvalidOperationException(
                          $"A seat changed in session {trainingSessionId.Value}, which is not published.");

        return new SeatChange(
            session.TrainingId.Value,
            session.TrainerId.Value,
            session.Occurrences.Max(occurrence => occurrence.Occupancy.TakenFor(seat)),
            seat == DeliveryChoice.Onsite ? session.Delivery?.OnsiteCapacity?.Seats : null,
            session.Occurrences.Min(occurrence => occurrence.Schedule.StartsAt));
    }

    /// <summary>The fact a seat taken becomes, the session's side read here.</summary>
    /// <param name="enrolled">The enrollment's event.</param>
    /// <returns>The fact.</returns>
    internal ParticipantEnrolledIntegrationEvent Of(ParticipantEnrolledDomainEvent enrolled) =>
        new(enrolled.EnrollmentId.Value, enrolled.TrainingSessionId.Value, TrainingId, TrainerId,
            enrolled.Participant.Value, enrolled.Seat.Name, SeatsTaken, Seats, StartsAt);

    /// <summary>The fact a seat given back becomes, the session's side read here.</summary>
    /// <param name="withdrew">The enrollment's event.</param>
    /// <returns>The fact.</returns>
    internal ParticipantWithdrewIntegrationEvent Of(ParticipantWithdrewDomainEvent withdrew) =>
        new(withdrew.EnrollmentId.Value, withdrew.TrainingSessionId.Value, TrainingId, TrainerId,
            withdrew.Participant.Value, withdrew.Seat.Name, SeatsTaken, Seats, StartsAt);
}
