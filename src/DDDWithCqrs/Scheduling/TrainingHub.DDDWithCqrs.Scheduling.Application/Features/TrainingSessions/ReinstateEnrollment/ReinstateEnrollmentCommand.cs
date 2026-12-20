using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ReinstateEnrollment;

/// <summary>Correct an exclusion as an administrator.</summary>
public sealed class ReinstateEnrollmentCommand : ICommand<Result>
{
    /// <summary>The caller's session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The selected enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>Facts supporting the decision.</summary>
    public string Justification { get; init; } = null!;
}

/// <summary>Correct an exclusion as an administrator.</summary>
public sealed class ReinstateEnrollmentCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository attendanceSheets,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ReinstateEnrollmentCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ReinstateEnrollmentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentDiscipline.ReinstateAsync(
            trainingSessionRepository, enrollmentRepository, attendanceSheets, unitOfWork, currentUserService, timeProvider,
            request.TrainingSessionId, request.EnrollmentId, request.Justification, cancellationToken);
    }
}
