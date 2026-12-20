using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ExcludeEnrollment;

/// <summary>Exclude a participant from a session in progress.</summary>
public sealed class ExcludeEnrollmentCommand : ICommand<Result>
{
    /// <summary>The caller's session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The selected enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>The selected grounds, distinct from a reprimand's severity.</summary>
    public string Motive { get; init; } = null!;

    /// <summary>The explanation communicated in person.</summary>
    public string? Explanation { get; init; }
}

/// <summary>Exclude a participant from a session in progress.</summary>
public sealed class ExcludeEnrollmentCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ExcludeEnrollmentCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ExcludeEnrollmentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentDiscipline.ExcludeAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            request.TrainingSessionId, request.EnrollmentId, request.Motive, request.Explanation, cancellationToken);
    }
}
