using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;

/// <summary>Request review of a mark on the caller’s enrollment.</summary>
public sealed class RequestAttendanceReviewCommand : ICommand<Result>
{
    /// <summary>The enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The occurrence.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The proposed mark.</summary>
    public required string RequestedMark { get; init; }

    /// <summary>Whether this is an appeal.</summary>
    public required bool Appeal { get; init; }
}

/// <summary>Save the change only after all guards pass.</summary>
public sealed class RequestAttendanceReviewCommandHandler(
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository sheets, ISchedulingUnitOfWork unitOfWork,
    ICurrentUserService currentUserService, TimeProvider timeProvider)
    : ICommandHandler<RequestAttendanceReviewCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RequestAttendanceReviewCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = new AttendanceReviewRequest(request.RequestedMark, request.Appeal);
        return await AttendanceReviewChange.RequestAsync(enrollmentRepository, sheets, unitOfWork,
            request.EnrollmentId, request.TrainingOccurrenceId, UserId.Create(currentUserService.UserId),
            input, timeProvider.GetUtcNow(), cancellationToken);
    }
}
