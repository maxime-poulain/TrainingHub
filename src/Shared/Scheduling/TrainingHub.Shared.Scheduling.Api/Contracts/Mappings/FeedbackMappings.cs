using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Expose what a survey lets its readers know.</summary>
public static class FeedbackMappings
{
    /// <summary>Map the invitation of one enrollment to its participant.</summary>
    public static FeedbackInvitationHttpResponse ToHttp(this FeedbackInvitationDto invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        return new FeedbackInvitationHttpResponse { ClosesAt = invitation.ClosesAt, Answered = invitation.Answered };
    }

    /// <summary>Map the results of a survey.</summary>
    public static SessionFeedbackHttpResponse ToHttp(this SessionFeedbackDto feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);
        return new SessionFeedbackHttpResponse
        {
            Availability = feedback.Availability,
            ClosesAt = feedback.ClosesAt,
            Content = feedback.Content,
            Trainer = feedback.Trainer,
            Organization = feedback.Organization,
            Recommendation = feedback.Recommendation
        };
    }

    /// <summary>Map one page of surveyed sessions.</summary>
    public static List<SurveyedSessionHttpResponse> ToHttp(this IEnumerable<SurveyedSessionDto> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return
        [
            .. sessions.Select(session => new SurveyedSessionHttpResponse
            {
                TrainingSessionId = session.TrainingSessionId,
                TrainingTitle = session.TrainingTitle,
                StartsAt = session.StartsAt,
                EndsAt = session.EndsAt,
                Feedback = session.Feedback.ToHttp()
            })
        ];
    }
}
