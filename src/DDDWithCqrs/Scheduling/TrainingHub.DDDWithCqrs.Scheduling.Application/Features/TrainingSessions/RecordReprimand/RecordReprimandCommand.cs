using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordReprimand;

/// <summary>Record a reprimand without ending the enrollment.</summary>
public sealed class RecordReprimandCommand : ICommand<Result>
{
    /// <summary>The caller's session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The selected enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>Minor or serious.</summary>
    public string Severity { get; init; } = null!;

    /// <summary>Facts supporting the decision.</summary>
    public string Justification { get; init; } = null!;
}

/// <summary>Record a reprimand without ending the enrollment.</summary>
public sealed class RecordReprimandCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RecordReprimandCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RecordReprimandCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentDiscipline.RecordReprimandAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            request.TrainingSessionId, request.EnrollmentId, request.Severity, request.Justification, cancellationToken);
    }
}
