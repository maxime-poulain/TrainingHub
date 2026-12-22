using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// How a survey reaches its readers, written once for both stacks. What can be shown is decided by
/// <see cref="FeedbackAverages"/> and nowhere else.
/// </summary>
public static class FeedbackProjections
{
    /// <summary>What the trainer and the administration read of a survey at an instant.</summary>
    /// <param name="closesAt">When the survey stops accepting answers.</param>
    /// <param name="tally">The ratings received.</param>
    /// <param name="now">The instant of the read.</param>
    /// <returns>The read model: the averages, or only why there are none.</returns>
    public static SessionFeedbackDto ToFeedbackDto(DateTimeOffset closesAt, FeedbackTally tally, DateTimeOffset now)
        => FeedbackAverages.Create(tally, closesAt, now).Match(
            averages => new SessionFeedbackDto
            {
                Availability = SessionFeedbackDto.Available,
                ClosesAt = closesAt,
                Content = averages.Content,
                Trainer = averages.Trainer,
                Organization = averages.Organization,
                Recommendation = averages.Recommendation
            },
            errors => new SessionFeedbackDto
            {
                Availability = errors.Any(error => error.ErrorCode == FeedbackSurveyErrorCodes.StillOpen)
                    ? SessionFeedbackDto.Open
                    : SessionFeedbackDto.TooFewAnswers,
                ClosesAt = closesAt
            });

    /// <summary>Joins each surveyed session to what the Catalog calls its training.</summary>
    /// <param name="page">The sessions, as read.</param>
    /// <param name="titles">Where a training's title is asked.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same page, with its titles.</returns>
    public static async Task<PagedResult<SurveyedSessionDto>> WithTitlesAsync(
        this PagedResult<SurveyedSessionDto> page, ITrainingTitleQuery titles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(titles);

        var found = await titles.FindTitlesAsync([.. page.Items.Select(item => item.TrainingId).Distinct()], cancellationToken);
        return page.Map(item => item with { TrainingTitle = found.GetValueOrDefault(item.TrainingId) });
    }

    /// <summary>Joins each enrollment of a page to the survey that invites it, if one does.</summary>
    /// <param name="page">The enrollments with their sessions.</param>
    /// <param name="invitations">Where the invitations are asked.</param>
    /// <param name="now">The instant of the read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same page.</returns>
    public static async Task<PagedResult<EnrollmentDto>> WithFeedbackAsync(
        this PagedResult<EnrollmentDto> page,
        IFeedbackInvitationQuery invitations,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(invitations);

        var found = await invitations.GetByEnrollmentIdsAsync(
            [.. page.Items.Where(MayBeInvited).Select(item => item.Id)], now, cancellationToken);
        return page.Map(item => item with { Feedback = found.GetValueOrDefault(item.Id) });
    }

    /// <summary>Joins one enrollment to the survey that invites it, if one does.</summary>
    /// <param name="enrollment">The enrollment with its session.</param>
    /// <param name="invitations">Where the invitation is asked.</param>
    /// <param name="now">The instant of the read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same enrollment.</returns>
    public static async Task<EnrollmentDto> WithFeedbackAsync(
        this EnrollmentDto enrollment,
        IFeedbackInvitationQuery invitations,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(invitations);

        return MayBeInvited(enrollment)
            ? enrollment with
            {
                Feedback = (await invitations.GetByEnrollmentIdsAsync([enrollment.Id], now, cancellationToken))
                    .GetValueOrDefault(enrollment.Id)
            }
            : enrollment;
    }

    // Only a completed session has a survey, so most pages ask nothing.
    private static bool MayBeInvited(EnrollmentDto enrollment)
        => enrollment.Status == EnrollmentStatus.Confirmed.Name
           && enrollment.Session?.Status == TrainingSessionStatus.Completed.Name;
}
