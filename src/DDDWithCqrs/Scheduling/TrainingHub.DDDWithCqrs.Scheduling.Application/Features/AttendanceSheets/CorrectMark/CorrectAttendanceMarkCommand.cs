using TrainingHub.Shared.CQS;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectMark;

/// <summary>Replace a recorded mark as an administrator.</summary>
public sealed class CorrectAttendanceMarkCommand : ICommand<Result>
{
    /// <summary>Occurrence on the existing sheet.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Enrollment on that sheet.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>Mark displayed before confirmation.</summary>
    public required string ExpectedMark { get; init; }

    /// <summary>Replacement attendance mark.</summary>
    public required string Mark { get; init; }

    /// <summary>Confidential justification for this change.</summary>
    public required string Reason { get; init; }
}

/// <summary>Load only the sheet and take the author from the caller.</summary>
public sealed class CorrectAttendanceMarkCommandHandler(
    IAttendanceSheetRepository sheets,
    ISchedulingUnitOfWork unitOfWork,
    ICurrentUserService currentUser,
    TimeProvider timeProvider) : ICommandHandler<CorrectAttendanceMarkCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CorrectAttendanceMarkCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AdministrativeAttendanceChange.CorrectAsync(sheets, unitOfWork, UserId.Create(currentUser.UserId),
            request.TrainingOccurrenceId, request.EnrollmentId, request.ExpectedMark, request.Mark, request.Reason,
            timeProvider.GetUtcNow(), cancellationToken);
    }
}
