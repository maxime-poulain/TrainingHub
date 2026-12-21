using System.Linq.Expressions;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The session an enrollment is for, as its participant reads it, and how it joins the enrollments
/// read before it — written once for both stacks (ADR 0128).
/// </summary>
/// <remarks>
/// Sessions, training visibility and refunds are read in batches. The title belongs to the individual
/// enrollment because a member can withdraw and enroll again after a rename.
/// </remarks>
public static class EnrollmentSessionProjections
{
    /// <summary>
    /// The projection of a session's participant-facing facts, for a query to translate. The title
    /// is not the session's to give, and joins later.
    /// </summary>
    public static readonly Expression<Func<TrainingSession, EnrollmentSessionDto>> ToEnrollmentSessionDtoExpression =
        session => new EnrollmentSessionDto
        {
            Id = session.Id.Value,
            TrainingId = session.TrainingId.Value,
            TrainerId = session.TrainerId.Value,
            Status = session.Status.Name,
            CancellationCause = CauseOf(session.Cancellation),
            Mode = ModeOf(session.Delivery),
            City = CityOf(session.Delivery),
            EveryAccess = SessionAccess.Of(session.Delivery),
            Occurrences = session.Occurrences
                .OrderBy(occurrence => occurrence.Schedule.StartsAt)
                .Select(occurrence => OccurrenceOf(occurrence))
                .ToList()
        };

    // Reading the mapped history requires the occurrence, as in TrainingSessionProjections.
    // The participant sees the earlier start alone. Rescheduling notes stay with the trainer.
    private static EnrollmentOccurrenceDto OccurrenceOf(TrainingOccurrence occurrence) => new()
    {
        Id = occurrence.Id.Value,
        StartsAt = occurrence.Schedule.StartsAt,
        EndsAt = occurrence.Schedule.EndsAt,
        Postponed = occurrence.PostponedAt.HasValue,
        InterruptedStart = occurrence.InterruptedStart
    };

    // Compiled once for the lifetime of the process, for the stack that maps aggregates.
    private static readonly Func<TrainingSession, EnrollmentSessionDto> Compiled =
        ToEnrollmentSessionDtoExpression.Compile();

    /// <summary>
    /// Projects a session the layered stack has loaded.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>Its participant-facing facts, without the title.</returns>
    public static EnrollmentSessionDto ToEnrollmentSessionDto(this TrainingSession session) => Compiled(session);

    /// <summary>
    /// Joins each enrollment of a page to its session and its training's title.
    /// </summary>
    /// <param name="page">The enrollments, as read.</param>
    /// <param name="sessions">Their sessions' facts, by session.</param>
    /// <param name="titles">Where the current visibility of a training is checked.</param>
    /// <param name="refunds">Refunds after cancellation or completion.</param>
    /// <param name="exclusions">Prorated refunds established for exclusions.</param>
    /// <param name="now">The instant shared by every enrollment in this read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same page, each enrollment with its session.</returns>
    public static async Task<PagedResult<EnrollmentDto>> WithSessionsAsync(
        this PagedResult<EnrollmentDto> page,
        IReadOnlyDictionary<Guid, EnrollmentSessionDto> sessions,
        ITrainingTitleQuery titles,
        IEnrollmentRefundQuery refunds,
        IExclusionRefundQuery exclusions,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentNullException.ThrowIfNull(refunds);
        ArgumentNullException.ThrowIfNull(exclusions);

        var visibility = await titles.FindVisibilityAsync(
            [.. sessions.Values.Select(item => item.TrainingId).Distinct()], cancellationToken);

        var amounts = await refunds.GetByEnrollmentIdsAsync(
            [.. page.Items.Where(item => NeedsRefundDecision(item, sessions.GetValueOrDefault(item.TrainingSessionId))).Select(item => item.Id)], cancellationToken);

        var prorated = await exclusions.GetByEnrollmentIdsAsync(
            [.. page.Items.Where(item => item.ExcludedAt.HasValue).Select(item => item.Id)], cancellationToken);

        return page.Map(enrollment => ReadBy(enrollment, sessions.GetValueOrDefault(enrollment.TrainingSessionId), visibility,
            amounts.GetValueOrDefault(enrollment.Id), prorated.GetValueOrDefault(enrollment.Id), now));
    }

    /// <summary>
    /// Joins one enrollment to its session and its training's title.
    /// </summary>
    /// <param name="enrollment">The enrollment, as read.</param>
    /// <param name="session">Its session's facts, or <see langword="null"/> when none was found.</param>
    /// <param name="titles">Where the current visibility of a training is checked.</param>
    /// <param name="refunds">Refunds after cancellation or completion.</param>
    /// <param name="exclusions">Prorated refunds established for exclusions.</param>
    /// <param name="now">The instant shared by every enrollment in this read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The enrollment with its session.</returns>
    public static async Task<EnrollmentDto> WithSessionAsync(
        this EnrollmentDto enrollment,
        EnrollmentSessionDto? session,
        ITrainingTitleQuery titles,
        IEnrollmentRefundQuery refunds,
        IExclusionRefundQuery exclusions,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentNullException.ThrowIfNull(refunds);
        ArgumentNullException.ThrowIfNull(exclusions);

        var visibility = await titles.FindVisibilityAsync(
            session is null ? [] : [session.TrainingId], cancellationToken);

        var amount = NeedsRefundDecision(enrollment, session)
            ? (await refunds.GetByEnrollmentIdsAsync([enrollment.Id], cancellationToken)).GetValueOrDefault(enrollment.Id)
            : null;

        var prorated = enrollment.ExcludedAt.HasValue
            ? (await exclusions.GetByEnrollmentIdsAsync([enrollment.Id], cancellationToken)).GetValueOrDefault(enrollment.Id)
            : null;

        return ReadBy(enrollment, session, visibility, amount, prorated, now);
    }

    private static bool NeedsRefundDecision(EnrollmentDto enrollment, EnrollmentSessionDto? session) =>
        enrollment.CanceledAt.HasValue ||
        (enrollment.Status == EnrollmentStatus.Confirmed.Name && session?.Status == TrainingSessionStatus.Completed.Name);

    // The session as this enrollment's holder reads it: each occurrence with the seat they hold for it
    // (ADR 0142), the access of those seats while they take part, and never what the session gives
    // every seat (ADR 0138).
    private static EnrollmentDto ReadBy(
        EnrollmentDto enrollment,
        EnrollmentSessionDto? session,
        IReadOnlyDictionary<Guid, TrainingVisibility> visibility,
        EnrollmentRefundDto? refund,
        decimal? exclusionRefund,
        DateTimeOffset now)
    {
        if (session is null)
        {
            return enrollment with { TitleAtEnrollment = null, IsActive = false, Session = null };
        }

        var training = visibility.GetValueOrDefault(session.TrainingId);
        List<EnrollmentOccurrenceDto> occurrences =
            [.. session.Occurrences.Select(occurrence => occurrence with { Seat = SeatOn(enrollment, occurrence.Id) })];
        var status = EnrollmentStatus.FromName(enrollment.Status);
        var sessionStatus = TrainingSessionStatus.FromName(session.Status);
        var scheduled = occurrences.FindAll(day => !day.Postponed);
        var lastEnd = scheduled.Max(day => (DateTimeOffset?)day.EndsAt);
        var active = status.IsActiveAt(sessionStatus, lastEnd, now, datesPending: scheduled.Count < occurrences.Count);

        return enrollment with
        {
            TitleAtEnrollment = null,
            IsActive = active,
            FullRefundDue = enrollment.FullRefundDue ?? refund?.FullRefundDue,
            PartialRefundDue = refund?.PartialRefundDue,
            RefundPending = refund?.RefundPending ?? false,
            ExclusionRefundDue = exclusionRefund,
            RefusedByTrainerId = enrollment.RefusedAt.HasValue ? session.TrainerId : null,
            Session = session with
            {
                TrainingTitle = training?.Withheld == true ? null : enrollment.TitleAtEnrollment,
                IsTrainingOnOffer = training?.OnOffer == true,
                Occurrences = occurrences,
                Access = active && now < lastEnd
                    ? SessionAccess.For(enrollment.Status, [.. scheduled.Select(day => day.Seat!).Distinct()], session.EveryAccess)
                    : null,
                EveryAccess = null
            }
        };
    }

    // The domain's rule, read from what the enrollment's read model carries: the seat of the last
    // change made for the occurrence, or the seat enrolled in.
    private static string SeatOn(EnrollmentDto enrollment, Guid trainingOccurrenceId) =>
        enrollment.SeatChanges.LastOrDefault(change => change.TrainingOccurrenceId == trainingOccurrenceId)?.NewSeat
        ?? enrollment.Seat;

    // What participants are told: the cause, never the note.
    private static string? CauseOf(SessionCancellation? cancellation) => cancellation?.Cause.Name;

    private static string? ModeOf(DeliveryConfiguration? delivery) => delivery?.Mode.Name;

    private static string? CityOf(DeliveryConfiguration? delivery) => delivery?.Location?.Address.City;
}
