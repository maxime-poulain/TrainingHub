using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetById;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetById;

/// <summary>
/// Reads one enrollment, and only if the caller is its participant.
/// </summary>
/// <remarks>
/// The clause on the participant is part of the query, so an enrollment of somebody else's is not
/// found rather than read and refused (ADR 0122, ADR 0127).
/// </remarks>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="names">The name the member registered.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="trainingTitles">What the Catalog calls a training (ADR 0128).</param>
/// <param name="trainingOffers">Which trainings anybody can still open in the catalog (ADR 0185).</param>
/// <param name="trainerPages">Which refusing trainers still have a public page (ADR 0208).</param>
/// <param name="exclusions">Exclusion refunds for the participant.</param>
/// <param name="refunds">Refunds after cancellation or completion.</param>
/// <param name="feedback">The surveys that invite the participant or have their answer (ADR 0220).</param>
/// <param name="makeUps">The classes the participant makes up in another session (ADR 0200).</param>
/// <param name="timeProvider">The clock for enrollment activity and access.</param>
public sealed class GetEnrollmentByIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    IAccountNameStore names,
    ICurrentUserService currentUserService,
    ITrainingTitleQuery trainingTitles,
    ITrainingOfferQuery trainingOffers,
    ITrainerPublicPageQuery trainerPages,
    IExclusionRefundQuery exclusions,
    IEnrollmentRefundQuery refunds,
    IFeedbackInvitationQuery feedback,
    IMakeUpQuery makeUps,
    TimeProvider timeProvider)
    : IQueryHandler<GetEnrollmentByIdQuery, EnrollmentDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The enrollment, or <see langword="null"/> when the caller has no such enrollment.</returns>
    public async ValueTask<EnrollmentDto?> Handle(GetEnrollmentByIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();

        var enrollmentId = EnrollmentId.Create(request.Id);
        var participant = UserId.Create(currentUserService.UserId);

        var enrollment = await schedulingDbContext.VisibleEnrollments(now)
            .AsNoTracking()
            .Where(enrollment => enrollment.Id == enrollmentId && enrollment.Participant == participant)
            .Select(EnrollmentProjections.ToDtoExpression)
            .FirstOrDefaultAsync(cancellationToken);

        if (enrollment is null)
        {
            return null;
        }

        var sessionId = TrainingSessionId.Create(enrollment.TrainingSessionId);
        var session = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == sessionId)
            .Select(EnrollmentSessionProjections.ToEnrollmentSessionDtoExpression)
            .FirstOrDefaultAsync(cancellationToken);

        var read = await enrollment.WithSessionAsync(
            session, trainingTitles, trainingOffers, trainerPages, refunds, exclusions, now, cancellationToken);
        var detail = await read.WithFeedbackAsync(feedback, now, cancellationToken);
        if (!detail.NeedsAttendanceSheets(now))
        {
            return detail.WithParticipation([], now);
        }

        var evidence = await schedulingDbContext.AttendanceSheets.AsNoTracking()
            .Where(sheet => sheet.TrainingSessionId == sessionId).ToListAsync(cancellationToken);
        var participation = detail.WithParticipation(evidence, now)
            .WithMakeUps(await makeUps.GetByEnrollmentAsync(detail.Id, now, cancellationToken), evidence, now);
        return participation.CanHaveStatement(now)
            ? await participation.WithStatementAsync(evidence, names, currentUserService.UserId, now, cancellationToken)
            : participation;
    }
}
