using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>
/// Translates what Scheduling's application layer answers into what the API publishes.
/// </summary>
/// <remarks>
/// One translation for both hosts: two hosts advertised as serving the same REST API cannot be
/// allowed to describe the same session differently.
/// </remarks>
public static class SchedulingToHttpMappings
{
    /// <summary>
    /// Publishes a training session read model.
    /// </summary>
    /// <param name="trainingSession">The read model.</param>
    /// <returns>The contract.</returns>
    public static TrainingSessionHttpResponse ToHttp(this TrainingSessionDto trainingSession)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);

        return new TrainingSessionHttpResponse
        {
            Id = trainingSession.Id,
            TrainingId = trainingSession.TrainingId,
            Status = trainingSession.Status,
            Occurrences =
            [
                .. trainingSession.Occurrences.Select(occurrence => new TrainingOccurrenceHttpResponse
                {
                    Id = occurrence.Id,
                    StartsAt = occurrence.StartsAt,
                    EndsAt = occurrence.EndsAt,
                    Reschedules =
                    [
                        .. occurrence.Reschedules.Select(reschedule => new OccurrenceRescheduleHttpResponse
                        {
                            PreviousStartsAt = reschedule.PreviousStartsAt,
                            PreviousEndsAt = reschedule.PreviousEndsAt,
                            StartsAt = reschedule.StartsAt,
                            EndsAt = reschedule.EndsAt,
                            Reason = reschedule.Reason,
                            RescheduledAt = reschedule.RescheduledAt,
                            Note = reschedule.Note
                        })
                    ]
                })
            ],
            Delivery = trainingSession.Delivery?.ToHttp(),
            EnrollmentOpensAt = trainingSession.EnrollmentOpensAt,
            EnrollmentClosesAt = trainingSession.EnrollmentClosesAt,
            MinimumParticipants = trainingSession.MinimumParticipants,
            Price = trainingSession.Price is null ? null : new TrainingSessionPriceHttpResponse
            {
                AmountExcludingVat = trainingSession.Price.AmountExcludingVat,
                VatRate = trainingSession.Price.VatRate,
                Vat = trainingSession.Price.Vat,
                AmountIncludingVat = trainingSession.Price.AmountIncludingVat
            },
            OnsiteSeatsTaken = trainingSession.OnsiteSeatsTaken,
            RemoteSeatsTaken = trainingSession.RemoteSeatsTaken,
            EnrollmentHasBegun = trainingSession.EnrollmentHasBegun,
            EnrollmentSettled = trainingSession.EnrollmentSettled,
            KeptForItsParticipants = trainingSession.KeptForItsParticipants,
            Cancellation = trainingSession.Cancellation is null ? null : new TrainingSessionCancellationHttpResponse
            {
                Cause = trainingSession.Cancellation.Cause,
                CanceledAt = trainingSession.Cancellation.CanceledAt,
                ByTheSystem = trainingSession.Cancellation.ByTheSystem,
                Note = trainingSession.Cancellation.Note
            }
        };
    }

    private static TrainingSessionDeliveryHttpResponse ToHttp(this TrainingSessionDeliveryDto delivery)
        => new()
        {
            Mode = delivery.Mode,
            Place = delivery.Place is null ? null : new TrainingSessionPlaceHttpResponse
            {
                VenueName = delivery.Place.VenueName,
                Street = delivery.Place.Street,
                PostalCode = delivery.Place.PostalCode,
                City = delivery.Place.City,
                AccessInstructions = delivery.Place.AccessInstructions
            },
            OnsiteCapacity = delivery.OnsiteCapacity,
            RemoteRoom = delivery.RemoteRoom is null ? null : new TrainingSessionRemoteRoomHttpResponse
            {
                Url = delivery.RemoteRoom.Url,
                Instructions = delivery.RemoteRoom.Instructions
            },
            RemoteCapacity = delivery.RemoteCapacity
        };
}
