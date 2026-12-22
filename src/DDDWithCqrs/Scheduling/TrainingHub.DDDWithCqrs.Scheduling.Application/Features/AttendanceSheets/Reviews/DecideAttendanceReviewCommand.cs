using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;

/// <summary>Decide a pending challenge.</summary>
public sealed class DecideAttendanceReviewCommand : ICommand<Result>
{
    /// <summary>The enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The occurrence.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The submission being decided.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>Whether this is an appeal.</summary>
    public required bool Appeal { get; init; }

    /// <summary>The mark the administrator saw.</summary>
    public required string ExpectedMark { get; init; }

    /// <summary>Number of corrections when the administrator reviewed this mark.</summary>
    public required int ExpectedMarkRevision { get; init; }

    /// <summary>Whether to approve.</summary>
    public required bool Accepted { get; init; }

    /// <summary>Private reason for changing a mark.</summary>
    public string? Reason { get; init; }
}

/// <summary>Save the change only after all guards pass.</summary>
public sealed class DecideAttendanceReviewCommandHandler(
    IAttendanceSheetRepository sheetRepository, ISchedulingUnitOfWork unitOfWork,
    ICurrentUserService currentUserService, TimeProvider timeProvider)
    : ICommandHandler<DecideAttendanceReviewCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(DecideAttendanceReviewCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = new AttendanceDecisionRequest(request.RequestedAt, request.Appeal, request.ExpectedMark,
            request.ExpectedMarkRevision, request.Accepted, request.Reason);
        return await AdministrativeAttendanceChange.DecideAsync(sheetRepository, unitOfWork,
            request.EnrollmentId, request.TrainingOccurrenceId, currentUserService,
            input, timeProvider.GetUtcNow(), cancellationToken);
    }
}
