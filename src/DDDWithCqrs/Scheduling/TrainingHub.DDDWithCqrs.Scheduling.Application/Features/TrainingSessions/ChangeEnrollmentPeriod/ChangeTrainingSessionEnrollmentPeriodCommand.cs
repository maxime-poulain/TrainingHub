using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;

/// <summary>
/// Says when a training session can be enrolled in, or changes it.
/// </summary>
/// <remarks>
/// Two days and two times of day, read in Brussels local time, the way an occurrence is planned:
/// the domain turns them into instants and refuses a time the clocks skip or repeat.
/// </remarks>
public sealed class ChangeTrainingSessionEnrollmentPeriodCommand : ICommand<Result>
{
    /// <summary>
    /// The session to describe.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The day enrollment opens, in Brussels.
    /// </summary>
    public DateOnly OpensOn { get; init; }

    /// <summary>
    /// The time of day enrollment opens, in Brussels.
    /// </summary>
    public TimeOnly OpensAt { get; init; }

    /// <summary>
    /// The day enrollment closes, in Brussels.
    /// </summary>
    public DateOnly ClosesOn { get; init; }

    /// <summary>
    /// The time of day enrollment closes, in Brussels.
    /// </summary>
    public TimeOnly ClosesAt { get; init; }

    /// <summary>
    /// The version the caller read, from <c>If-Match</c>: the change applies to it or not at all.
    /// </summary>
    public byte[] ExpectedVersion { get; init; } = [];
}

/// <summary>
/// Handles <see cref="ChangeTrainingSessionEnrollmentPeriodCommand"/>.
/// </summary>
/// <remarks>
/// The handler builds the change; <see cref="OwnTrainingSessionChange"/> makes it on the version the
/// caller read, and refuses a session that moved since rather than overwriting it (ADR 0010).
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class ChangeTrainingSessionEnrollmentPeriodCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ChangeTrainingSessionEnrollmentPeriodCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ChangeTrainingSessionEnrollmentPeriodCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();

        var changeResult = await OwnTrainingSessionChange.EditAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.ExpectedVersion,
            trainingSession => EnrollmentPeriod
                .CreateInBrusselsTime(request.OpensOn, request.OpensAt, request.ClosesOn, request.ClosesAt)
                .Match(period => trainingSession.ChangeEnrollmentPeriod(period, now), Result.Failure),
            cancellationToken);

        return changeResult.Match(_ => Result.Success(), Result.Failure);
    }
}
