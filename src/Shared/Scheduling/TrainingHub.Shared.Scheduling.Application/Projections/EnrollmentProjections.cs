using System.Linq.Expressions;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The one description of how an enrollment becomes its read model, used by both stacks.
/// </summary>
/// <remarks>
/// An expression the CQRS readers hand to the database, compiled once for the layered service —
/// the arrangement <see cref="TrainingSessionProjections"/> already has (ADR 0127).
/// </remarks>
public static class EnrollmentProjections
{
    /// <summary>
    /// The mapping, in the form EF Core can translate.
    /// </summary>
    public static readonly Expression<Func<Enrollment, EnrollmentDto>> ToDtoExpression = enrollment => new EnrollmentDto
    {
        Id = enrollment.Id.Value,
        ReconfirmedScheduleId = enrollment.ReconfirmedScheduleId == null ? null : enrollment.ReconfirmedScheduleId.Value,
        TrainingSessionId = enrollment.TrainingSessionId.Value,
        Seat = enrollment.Seat.Name,
        SeatChanges = SeatChangesOf(enrollment),
        AbsenceStatuses = AbsencesOf(enrollment),
        DeclinedOccurrences = DeclinedBy(enrollment),
        BreaksTaken = BreaksOf(enrollment),
        Accommodations = AccommodationsOf(enrollment),
        AgreedPrice = enrollment.AgreedPrice.ToPriceDto()!,
        AgreedTitle = AgreedTitleOf(enrollment),
        ConfirmedPrerequisites = ConfirmedBy(enrollment),
        PrerequisitesConfirmedAt = ConfirmedAt(enrollment),
        IncomingTransferId = enrollment.IncomingTransferId == null ? null : enrollment.IncomingTransferId.Value,
        OutgoingTransferId = enrollment.OutgoingTransferId == null ? null : enrollment.OutgoingTransferId.Value,
        FullRefundDue = RefundSettled(enrollment),
        RefundLostByTransfer = enrollment.RefundLostByTransfer,
        EnrolledAt = enrollment.EnrolledAt,
        Status = enrollment.Status.Name,
        WithdrawnAt = enrollment.WithdrawnAt,
        LeftAt = enrollment.LeftAt,
        ExcludedAt = enrollment.ExcludedAt,
        CanPayExclusionRefund = SignedOnTime(enrollment),
        SignatureDeadline = DeadlineOf(enrollment),
        RefusedAt = enrollment.RefusedAt,
        CanceledAt = enrollment.CanceledAt
    };

    private static readonly Func<Enrollment, EnrollmentDto> Compiled = ToDtoExpression.Compile();

    /// <summary>
    /// Maps an enrollment already loaded in memory.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <returns>The read model.</returns>
    public static EnrollmentDto ToDto(this Enrollment enrollment) => Compiled(enrollment);

    private static bool SignedOnTime(Enrollment enrollment) => enrollment.ExclusionDocument?.CanPay == true;

    private static DateOnly? DeadlineOf(Enrollment enrollment) => enrollment.ExclusionDocument?.SignatureDeadline;

    // Settled with the end of the enrollment itself: a refusal, or a withdrawal made in time.
    private static decimal? RefundSettled(Enrollment enrollment) =>
        (enrollment.RefusalRefundDue ?? enrollment.WithdrawalRefundDue)?.AmountIncludingVat;

    private static string? AgreedTitleOf(Enrollment enrollment) => enrollment.AgreedTitle?.Value;

    private static string? ConfirmedBy(Enrollment enrollment) => enrollment.PrerequisitesDeclaration?.Text;

    private static DateTimeOffset? ConfirmedAt(Enrollment enrollment) => enrollment.PrerequisitesDeclaration?.DeclaredAt;

    // A method rather than an initializer inside the expression: the changes are one stored
    // document on the enrollment's row, mapped through a field the expression cannot name, so the
    // database hands back the enrollment whole and its parts are read here, on the client.
    private static List<EnrollmentSeatChangeDto> SeatChangesOf(Enrollment enrollment)
        =>
        [
            .. enrollment.SeatChanges.Select(change => new EnrollmentSeatChangeDto
            {
                TrainingOccurrenceId = change.TrainingOccurrenceId.Value,
                PreviousSeat = change.PreviousSeat.Name,
                NewSeat = change.NewSeat.Name,
                ChangedAt = change.ChangedAt
            })
        ];

    private static Dictionary<Guid, DateTimeOffset> DeclinedBy(Enrollment enrollment)
        => enrollment.DeclinedOccurrences.ToDictionary(declined => declined.TrainingOccurrenceId.Value, declined => declined.DeclinedAt);

    private static List<ParticipationBreak> BreaksOf(Enrollment enrollment) => [.. enrollment.ParticipationBreaks];

    private static OwnAccommodationsDto? AccommodationsOf(Enrollment enrollment)
        => enrollment.AccommodationRequest is { } request
            ? new OwnAccommodationsDto([.. request.Needs.Select(need => need.Name)], request.Consent.GivenAt)
            : null;

    private static Dictionary<Guid, string> AbsencesOf(Enrollment enrollment)
        => enrollment.AbsenceReports.ToDictionary(report => report.TrainingOccurrenceId.Value, report => report.Status);
}
