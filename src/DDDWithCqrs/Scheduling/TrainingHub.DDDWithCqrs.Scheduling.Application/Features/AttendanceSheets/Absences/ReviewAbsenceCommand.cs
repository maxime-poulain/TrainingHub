using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;

/// <summary>Review an advance declaration, independently of attendance.</summary>
public sealed class ReviewAbsenceCommand : ICommand<Result>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>The declaration being decided.</summary>
    public DateTimeOffset ReportedAt { get; init; }

    /// <summary>Whether justification was accepted.</summary>
    public bool Accepted { get; init; }
}

/// <summary>Apply the shared declaration rules.</summary>
public sealed class ReviewAbsenceCommandHandler(
    ITrainingSessionRepository sessions,
    IEnrollmentRepository enrollments,
    ICurrentUserService caller,
    TimeProvider clock,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ReviewAbsenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ReviewAbsenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AbsenceChange.ReviewAsync(sessions, enrollments, unitOfWork, request.TrainingSessionId,
            request.TrainingOccurrenceId, request.EnrollmentId, caller,
            new ReviewAbsenceRequest(request.Accepted, request.ReportedAt), clock.GetUtcNow(), cancellationToken);
    }
}
