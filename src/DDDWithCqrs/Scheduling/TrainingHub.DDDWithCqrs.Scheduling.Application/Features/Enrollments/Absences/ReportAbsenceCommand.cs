using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Absences;

/// <summary>Report an advance declaration, independently of attendance.</summary>
public sealed class ReportAbsenceCommand : ICommand<Result>
{
    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>Whether to request administrative review.</summary>
    public bool RequestJustification { get; init; }
}

/// <summary>Apply the shared declaration rules.</summary>
public sealed class ReportAbsenceCommandHandler(
    ITrainingSessionRepository sessions,
    IEnrollmentRepository enrollments,
    ICurrentUserService caller,
    TimeProvider clock,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ReportAbsenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ReportAbsenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AbsenceChange.ChangeAsync(sessions, enrollments, unitOfWork, request.EnrollmentId,
            request.TrainingOccurrenceId, UserId.Create(caller.UserId),
            new ReportAbsenceRequest(request.RequestJustification), clock.GetUtcNow(), cancellationToken);
    }
}
