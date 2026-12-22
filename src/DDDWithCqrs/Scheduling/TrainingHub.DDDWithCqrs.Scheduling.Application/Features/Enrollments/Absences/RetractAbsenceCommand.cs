using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Absences;

/// <summary>Retract an advance declaration, independently of attendance.</summary>
public sealed class RetractAbsenceCommand : ICommand<Result>
{
    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; init; }
}

/// <summary>Apply the shared declaration rules.</summary>
public sealed class RetractAbsenceCommandHandler(
    ITrainingSessionRepository sessions,
    IEnrollmentRepository enrollments,
    ICurrentUserService caller,
    TimeProvider clock,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RetractAbsenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RetractAbsenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AbsenceChange.ChangeAsync(sessions, enrollments, unitOfWork, request.EnrollmentId,
            request.TrainingOccurrenceId, UserId.Create(caller.UserId),
            null, clock.GetUtcNow(), cancellationToken);
    }
}
