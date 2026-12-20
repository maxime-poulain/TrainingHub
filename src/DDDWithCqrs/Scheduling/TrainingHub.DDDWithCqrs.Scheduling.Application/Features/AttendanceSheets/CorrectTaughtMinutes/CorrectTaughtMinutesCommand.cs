using TrainingHub.Shared.CQS;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTaughtMinutes;

/// <summary>Correct the teaching time for a disputed occurrence.</summary>
public sealed class CorrectTaughtMinutesCommand : ICommand<Result>
{
    /// <summary>Occurrence on the existing sheet.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Minutes of instruction excluding breaks.</summary>
    public required int Minutes { get; init; }

    /// <summary>Previously reviewed value, or null for an uncorrected presumption.</summary>
    public int? ExpectedMinutes { get; init; }

    /// <summary>Confidential reason for the administrative correction.</summary>
    public required string Reason { get; init; }
}

/// <summary>Take the author and instant from the authenticated request.</summary>
public sealed class CorrectTaughtMinutesCommandHandler(
    IAttendanceSheetRepository sheets,
    ISchedulingUnitOfWork unitOfWork,
    ICurrentUserService currentUser,
    TimeProvider timeProvider)
    : ICommandHandler<CorrectTaughtMinutesCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CorrectTaughtMinutesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AdministrativeAttendanceChange.CorrectTaughtMinutesAsync(sheets, unitOfWork, UserId.Create(currentUser.UserId),
            request.TrainingOccurrenceId, request.ExpectedMinutes, request.Minutes, request.Reason,
            timeProvider.GetUtcNow(), cancellationToken);
    }
}
