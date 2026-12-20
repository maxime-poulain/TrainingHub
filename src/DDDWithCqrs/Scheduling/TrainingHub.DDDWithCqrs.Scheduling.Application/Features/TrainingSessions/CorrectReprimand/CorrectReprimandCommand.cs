using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.CorrectReprimand;

/// <summary>Correct a reprimand as an administrator.</summary>
public sealed class CorrectReprimandCommand : ICommand<Result>
{
    /// <summary>The caller's session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The selected enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>Position in the retained reprimand history.</summary>
    public int Index { get; init; }

    /// <summary>Facts supporting the decision.</summary>
    public string Justification { get; init; } = null!;
}

/// <summary>Correct a reprimand as an administrator.</summary>
public sealed class CorrectReprimandCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<CorrectReprimandCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CorrectReprimandCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentDiscipline.CorrectReprimandAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            request.TrainingSessionId, request.EnrollmentId, request.Index, request.Justification, cancellationToken);
    }
}
