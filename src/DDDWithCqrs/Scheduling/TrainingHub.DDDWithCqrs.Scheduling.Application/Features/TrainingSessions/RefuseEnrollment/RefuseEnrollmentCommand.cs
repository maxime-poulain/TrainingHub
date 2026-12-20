using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RefuseEnrollment;

/// <summary>Refuse a participant in the caller's session before it starts.</summary>
public sealed class RefuseEnrollmentCommand : ICommand<Result>
{
    /// <summary>The caller's session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The enrollment to end.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>The trainer's confidential reason.</summary>
    public string Motive { get; init; } = null!;

    /// <summary>Required only for Other.</summary>
    public string? Explanation { get; init; }
}

/// <summary>Runs a refusal under the current trainer's identity.</summary>
public sealed class RefuseEnrollmentCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RefuseEnrollmentCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RefuseEnrollmentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentChange.RefuseAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId, request.EnrollmentId, request.Motive, request.Explanation, timeProvider, cancellationToken);
    }
}
