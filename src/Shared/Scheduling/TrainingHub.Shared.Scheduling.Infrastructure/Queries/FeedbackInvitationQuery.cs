using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// The surveys come first, those still open and those already answered, so that nothing else is read for the
/// enrollments of older sessions. Who is invited is asked of <see cref="FeedbackSurvey.Invites"/>, the question
/// the survey asks itself when an answer arrives. Who wrote an answer is never read here: the enrollment is enough.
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
        var answers = await schedulingDbContext.FeedbackAnswers.AsNoTracking()
            .Where(answer => enrollments.Any(enrollment => enrollment.Id == answer.EnrollmentId))
            .Select(answer => new { answer.EnrollmentId, answer.TrainingSessionId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var removed = await schedulingDbContext.RemovedAnswers.AsNoTracking()
            .Where(answer => enrollments.Any(enrollment => enrollment.Id == answer.EnrollmentId))
            .Select(answer => new { answer.EnrollmentId, answer.TrainingSessionId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var answeredSessions = answers.Select(answer => answer.TrainingSessionId)
            .Concat(removed.Select(answer => answer.TrainingSessionId)).Distinct().ToList();
        var surveys = await schedulingDbContext.FeedbackSurveys
            .AsNoTracking()
            .Where(survey => (survey.ClosesAt > now || answeredSessions.Contains(survey.TrainingSessionId))
                && enrollments.Any(enrollment => enrollment.TrainingSessionId == survey.TrainingSessionId))
            .ToDictionaryAsync(survey => survey.TrainingSessionId, cancellationToken)
            .ConfigureAwait(false);
        if (surveys.Count == 0)
        {
            return [];
        }

        // Only an open survey asks who was present. An answer already given needs no sheet.
        var open = surveys.Values.Where(survey => survey.ClosesAt > now).Select(survey => survey.TrainingSessionId).ToList();
        var sheets = await schedulingDbContext.AttendanceSheets
            .AsNoTracking()
            .Where(sheet => open.Contains(sheet.TrainingSessionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var sessions = surveys.Keys.ToList();
        var candidates = await enrollments
            .Where(enrollment => sessions.Contains(enrollment.TrainingSessionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var answered = answers.Select(answer => answer.EnrollmentId).ToHashSet();
        var takenAway = removed.Select(answer => answer.EnrollmentId).ToHashSet();
        var participants = candidates.Select(enrollment => enrollment.Participant).Distinct().ToList();
        var rights = await schedulingDbContext.FeedbackRights
            .AsNoTracking()
            .Where(right => participants.Contains(right.Id))
            .ToDictionaryAsync(right => right.Id, cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. from enrollment in candidates
               let survey = surveys[enrollment.TrainingSessionId]
               let isRemoved = takenAway.Contains(enrollment.Id)
               let hasAnswered = isRemoved || answered.Contains(enrollment.Id)
               let suspendedUntil = FeedbackRight.SuspendedUntil(rights.GetValueOrDefault(enrollment.Participant), now)
               where hasAnswered || (survey.ClosesAt > now && FeedbackSurvey.Invites(enrollment, sheets))
               select new FeedbackInvitationDto(
                   enrollment.Id.Value, enrollment.Participant.Value, survey.ClosesAt, hasAnswered,
                   suspendedUntil is null, suspendedUntil, isRemoved)
        ];
    }
}
