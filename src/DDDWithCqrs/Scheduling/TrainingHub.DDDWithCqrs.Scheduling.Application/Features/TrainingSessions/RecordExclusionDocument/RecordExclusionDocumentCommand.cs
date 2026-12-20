using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordExclusionDocument;

/// <summary>Record a meeting, signature or refusal.</summary>
public sealed class RecordExclusionDocumentCommand : ICommand<Result>
{
    /// <summary>The caller's session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The selected enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>Meeting mode, signature method or refusal.</summary>
    public string Action { get; init; } = null!;
}

/// <summary>Record a meeting, signature or refusal.</summary>
public sealed class RecordExclusionDocumentCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RecordExclusionDocumentCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RecordExclusionDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentDiscipline.RecordExclusionDocumentAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            request.TrainingSessionId, request.EnrollmentId, request.Action, cancellationToken);
    }
}
