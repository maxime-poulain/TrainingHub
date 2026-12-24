using TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Map the visible assignments only.</summary>
public static class ReplacementMappings
{
    /// <summary>One page of teaching duties.</summary>
    public static List<ReplacementSessionHttpResponse> ToHttp(this IEnumerable<ReplacementSessionDto> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return [.. sessions.Select(session => new ReplacementSessionHttpResponse
        {
            TrainingSessionId = session.TrainingSessionId,
            Title = session.Title,
            CanReviewParticipants = session.CanReviewParticipants,
            CanceledOccurrences = session.CanceledOccurrences.ToHttp(),
            Slots = session.Slots.ConvertAll(slot => new ReplacementSlotHttpResponse
            {
                OccurrenceId = slot.OccurrenceId,
                AssignedTrainerId = slot.AssignedTrainerId,
                StartsAt = slot.StartsAt,
                EndsAt = slot.EndsAt,
                NeedsReplacement = slot.NeedsReplacement,
                Postponed = slot.Postponed,
                PostponedAt = slot.PostponedAt,
                CanPropose = slot.CanPropose,
                CanPostpone = slot.CanPostpone,
                CanCancel = slot.CanCancel,
                CanChangeVenue = slot.CanChangeVenue,
                Venue = slot.Venue?.ToHttp(),
                OnsiteSeatsTaken = slot.OnsiteSeatsTaken,
                AccommodationRequests = slot.AccommodationRequests,
                AccommodationsToCheck = slot.AccommodationsToCheck,
                VenueChanges = slot.VenueChanges.ToHttp(),
                CanViewAbsences = slot.CanViewAbsences,
                CanTakeAttendance = slot.CanTakeAttendance,
                CanTakeBack = slot.CanTakeBack,
                CanRequestReturn = slot.CanRequestReturn,
                HeldByAColleague = slot.HeldByAColleague,
                CanGiveUp = slot.CanGiveUp,
                AskedBack = slot.AskedBack,
                InvitationId = slot.InvitationId,
                CandidateId = slot.CandidateId,
                ProposedStart = slot.ProposedStart,
                ProposedEnd = slot.ProposedEnd,
                ExpiresAt = slot.ExpiresAt
            })
        })];
    }
}
