using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// The open surveys come first, so that nothing else is read for the enrollments of older sessions. Who is invited
/// is asked of <see cref="FeedbackSurvey.Invites"/>, the question the survey asks itself when an answer arrives.
/// </remarks>
public sealed class FeedbackInvitationQuery(SchedulingDbContext schedulingDbContext) : IFeedbackInvitationQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, FeedbackInvitationDto>> GetByEnrollmentIdsAsync(
        IReadOnlyCollection<Guid> enrollmentIds, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollmentIds);

        Dictionary<Guid, FeedbackInvitationDto> none = [];
        if (enrollmentIds.Count == 0)
        {
            return none;
        }

        var ids = enrollmentIds.Select(EnrollmentId.Create).ToList();
        return (await ReadAsync(enrollment => ids.Contains(enrollment.Id), now, cancellationToken))
            .ToDictionary(invitation => invitation.EnrollmentId);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, FeedbackInvitationDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);
        return (await ReadAsync(enrollment => enrollment.TrainingSessionId == sessionId, now, cancellationToken))
            .ToDictionary(invitation => invitation.ParticipantId);
    }

    private async Task<List<FeedbackInvitationDto>> ReadAsync(
        Expression<Func<Enrollment, bool>> asked, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var enrollments = schedulingDbContext.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.Status == EnrollmentStatus.Confirmed)
            .Where(asked);
        var surveys = await schedulingDbContext.FeedbackSurveys
            .AsNoTracking()
            .Where(survey => survey.ClosesAt > now
                && enrollments.Any(enrollment => enrollment.TrainingSessionId == survey.TrainingSessionId))
            .ToDictionaryAsync(survey => survey.TrainingSessionId, cancellationToken)
            .ConfigureAwait(false);
        if (surveys.Count == 0)
        {
            return [];
        }

        var sessions = surveys.Keys.ToList();
        var sheets = await schedulingDbContext.AttendanceSheets
            .AsNoTracking()
            .Where(sheet => sessions.Contains(sheet.TrainingSessionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var candidates = await enrollments
            .Where(enrollment => sessions.Contains(enrollment.TrainingSessionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. from enrollment in candidates
               let survey = surveys[enrollment.TrainingSessionId]
               let answered = survey.Receipts.Include(enrollment.Id)
               where answered || FeedbackSurvey.Invites(enrollment, sheets)
               select new FeedbackInvitationDto(
                   enrollment.Id.Value, enrollment.Participant.Value, survey.ClosesAt, answered)
        ];
    }
}
