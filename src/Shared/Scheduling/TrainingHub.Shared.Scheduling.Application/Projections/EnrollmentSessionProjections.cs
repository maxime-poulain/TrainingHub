using System.Linq.Expressions;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The session an enrollment is for, as its participant reads it, and how it joins the enrollments
/// read before it — written once for both stacks (ADR 0128).
/// </summary>
/// <remarks>
/// The sessions, training titles and refunds are each read in batches. The session and its training
/// are read as they are now, so a session moved or canceled since shows it, and so does a training
/// renamed or withdrawn from the catalog. The one thing copied is the title the participant enrolled
/// under, which the enrollment keeps and its read model already carries (ADR 0185).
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
            FirstScheduleId = session.FirstScheduleId.Value,
            TrainingId = session.TrainingId.Value,
            OpensAt = session.KeptForItsParticipants || session.EnrollmentPeriod == null ? null : session.EnrollmentPeriod.OpensAt,
            ClosesAt = session.EnrollmentPeriod == null ? null : session.EnrollmentPeriod.ClosesAt,
            TrainerId = session.TrainerId.Value,
            Status = session.Status.Name,
            CancellationCause = CauseOf(session.Cancellation),
            Mode = ModeOf(session.Delivery),
            City = CityOf(session.Delivery),
            EveryAccess = SessionAccess.Of(session.Delivery),
            CanceledOccurrences = CanceledIn(session.CanceledOccurrences),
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
        Postponed = occurrence.AwaitsNewDate,
        NeedsReplacement = occurrence.NeedsReplacement,
        InterruptedStart = occurrence.InterruptedStart,
        Schedule = occurrence.Schedule,
        Moves = occurrence.Reschedules,
        VenueChanged = occurrence.ReplacementVenue is not null,
        Access = occurrence.ReplacementVenue is { } venue ? SessionAccess.OnsiteAt(venue.Location) : null
    };

    // The cause is told, never the note, as for a session canceled whole.
    private static IReadOnlyList<EnrollmentCanceledOccurrenceDto> CanceledIn(IReadOnlyCollection<CanceledOccurrence> occurrences) =>
    [
        .. occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).Select(occurrence => new EnrollmentCanceledOccurrenceDto
        {
            Id = occurrence.TrainingOccurrenceId.Value,
            StartsAt = occurrence.Schedule.StartsAt,
            EndsAt = occurrence.Schedule.EndsAt,
            Cause = occurrence.Cancellation.Cause.Name,
            CanceledAt = occurrence.Cancellation.CanceledAt
        })
    ];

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
    /// <param name="titles">Where a training's title is asked.</param>
    /// <param name="offers">Where it is asked which trainings are still on offer.</param>
    /// <param name="pages">Where it is asked which refusing trainers still have a public page.</param>
    /// <param name="refunds">Refunds after cancellation or completion.</param>
    /// <param name="exclusions">Prorated refunds established for exclusions.</param>
    /// <param name="now">The instant shared by every enrollment in this read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same page, each enrollment with its session.</returns>
    public static async Task<PagedResult<EnrollmentDto>> WithSessionsAsync(
        this PagedResult<EnrollmentDto> page,
        IReadOnlyDictionary<Guid, EnrollmentSessionDto> sessions,
        ITrainingTitleQuery titles,
        ITrainingOfferQuery offers,
        ITrainerPublicPageQuery pages,
        IEnrollmentRefundQuery refunds,
        IExclusionRefundQuery exclusions,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(refunds);
        ArgumentNullException.ThrowIfNull(exclusions);

        var titled = await TitledAsync(sessions, titles, offers, cancellationToken);
        var reachable = await ReachableTrainersAsync(page.Items, sessions, pages, cancellationToken);

        var amounts = await refunds.GetByEnrollmentIdsAsync(
            [.. page.Items.Where(item => NeedsRefundDecision(item, sessions.GetValueOrDefault(item.TrainingSessionId))).Select(item => item.Id)], cancellationToken);

        var prorated = await exclusions.GetByEnrollmentIdsAsync(
            [.. page.Items.Where(item => item.ExcludedAt.HasValue).Select(item => item.Id)], cancellationToken);

        return page.Map(enrollment => ReadBy(enrollment, titled.GetValueOrDefault(enrollment.TrainingSessionId),
            amounts.GetValueOrDefault(enrollment.Id), prorated.GetValueOrDefault(enrollment.Id), reachable, now));
    }

    /// <summary>
    /// Joins one enrollment to its session and its training's title.
    /// </summary>
    /// <param name="enrollment">The enrollment, as read.</param>
    /// <param name="session">Its session's facts, or <see langword="null"/> when none was found.</param>
    /// <param name="titles">Where a training's title is asked.</param>
    /// <param name="offers">Where it is asked whether the training is still on offer.</param>
    /// <param name="pages">Where it is asked which refusing trainers still have a public page.</param>
    /// <param name="refunds">Refunds after cancellation or completion.</param>
    /// <param name="exclusions">Prorated refunds established for exclusions.</param>
    /// <param name="now">The instant shared by every enrollment in this read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The enrollment with its session.</returns>
    public static async Task<EnrollmentDto> WithSessionAsync(
        this EnrollmentDto enrollment,
        EnrollmentSessionDto? session,
        ITrainingTitleQuery titles,
        ITrainingOfferQuery offers,
        ITrainerPublicPageQuery pages,
        IEnrollmentRefundQuery refunds,
        IExclusionRefundQuery exclusions,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(refunds);
        ArgumentNullException.ThrowIfNull(exclusions);

        Dictionary<Guid, EnrollmentSessionDto> sessions = [];

        if (session is not null)
        {
            sessions[enrollment.TrainingSessionId] = session;
        }

        var titled = await TitledAsync(sessions, titles, offers, cancellationToken);
        var reachable = await ReachableTrainersAsync([enrollment], sessions, pages, cancellationToken);

        var amount = NeedsRefundDecision(enrollment, session)
            ? (await refunds.GetByEnrollmentIdsAsync([enrollment.Id], cancellationToken)).GetValueOrDefault(enrollment.Id)
            : null;

        var prorated = enrollment.ExcludedAt.HasValue
            ? (await exclusions.GetByEnrollmentIdsAsync([enrollment.Id], cancellationToken)).GetValueOrDefault(enrollment.Id)
            : null;

        return ReadBy(enrollment, titled.GetValueOrDefault(enrollment.TrainingSessionId), amount, prorated, reachable, now);
    }

    private static bool NeedsRefundDecision(EnrollmentDto enrollment, EnrollmentSessionDto? session) =>
        enrollment.CanceledAt.HasValue ||
        (enrollment.Status == EnrollmentStatus.Confirmed.Name && session?.Status == TrainingSessionStatus.Completed.Name);

    // What the Catalog says of every training the sessions deliver: what it is called now, which
    // of those it still holds anybody can open in the catalog (ADR 0185) and, of the ones nobody
    // can, which the administration withholds (ADR 0187). A page whose trainings are all on offer
    // asks the first two alone.
    private static async Task<IReadOnlyDictionary<Guid, EnrollmentSessionDto>> TitledAsync(
        IReadOnlyDictionary<Guid, EnrollmentSessionDto> sessions,
        ITrainingTitleQuery titles,
        ITrainingOfferQuery offers,
        CancellationToken cancellationToken)
    {
        if (sessions.Count == 0)
        {
            return sessions;
        }

        var found = await titles.FindTitlesAsync(
            [.. sessions.Values.Select(session => session.TrainingId).Distinct()], cancellationToken);

        var onOffer = await offers.FindOnOfferAsync([.. found.Keys], cancellationToken);

        Guid[] offTheOffer = [.. found.Keys.Where(training => !onOffer.Contains(training))];
        IReadOnlySet<Guid> withheld = offTheOffer.Length > 0
            ? await offers.FindWithheldAsync(offTheOffer, cancellationToken)
            : new HashSet<Guid>();

        return sessions.ToDictionary(
            entry => entry.Key,
            entry => entry.Value with
            {
                TrainingTitle = found.GetValueOrDefault(entry.Value.TrainingId),
                TrainingIsOnOffer = onOffer.Contains(entry.Value.TrainingId),
                TrainingIsWithheld = withheld.Contains(entry.Value.TrainingId)
            });
    }

    // The trainers who refused one of these enrollments and can still be written to: those with a
    // public page, which the Catalog alone knows (ADR 0208). Enrollments nobody refused ask nothing.
    private static async Task<IReadOnlySet<Guid>> ReachableTrainersAsync(
        IEnumerable<EnrollmentDto> enrollments,
        IReadOnlyDictionary<Guid, EnrollmentSessionDto> sessions,
        ITrainerPublicPageQuery pages,
        CancellationToken cancellationToken)
    {
        Guid[] refusing =
        [
            .. enrollments
                .Where(enrollment => enrollment.RefusedAt.HasValue)
                .Select(enrollment => sessions.GetValueOrDefault(enrollment.TrainingSessionId)?.TrainerId)
                .OfType<Guid>()
                .Distinct()
        ];

        return refusing.Length > 0
            ? await pages.FindWithPublicPageAsync(refusing, cancellationToken)
            : new HashSet<Guid>();
    }

    // The session as this enrollment's holder reads it: each occurrence with the seat they hold for it
    // (ADR 0142), the access of those seats while they take part, and never what the session gives
    // every seat (ADR 0138). An occurrence awaiting a new date keeps a former slot, which is no
    // appointment: it keeps nobody active, ends nothing and gives no way in (ADR 0186).
    private static EnrollmentDto ReadBy(
        EnrollmentDto enrollment,
        EnrollmentSessionDto? session,
        EnrollmentRefundDto? refund,
        decimal? exclusionRefund,
        IReadOnlySet<Guid> reachableTrainers,
        DateTimeOffset now)
    {
        if (session is null)
        {
            return enrollment with { IsActive = false, Session = null };
        }

        var status = EnrollmentStatus.FromName(enrollment.Status);
        var sessionStatus = TrainingSessionStatus.FromName(session.Status);
        var begun = session.Occurrences.Any(day => !day.NeedsReplacement && (day.InterruptedStart ?? day.StartsAt) <= now);
        var departureResult = status.CheckDeparture(sessionStatus, begun,
            session.Occurrences.Any(day => day.NeedsReplacement || day.EndsAt > now));
        var canLeave = departureResult.Match(() => true, _ => false);
        var mayDecline = status == EnrollmentStatus.Confirmed && sessionStatus == TrainingSessionStatus.Published;
        List<EnrollmentOccurrenceDto> occurrences = [.. session.Occurrences
            .Select(day => day with
            {
                Seat = SeatOn(enrollment, day.Id),
                DeclinedAt = enrollment.DeclinedOccurrences.TryGetValue(day.Id, out var declinedAt) ? declinedAt : null,
                OnBreak = !enrollment.DeclinedOccurrences.ContainsKey(day.Id)
                    && enrollment.BreaksTaken.Any(taken => taken.Covers(TrainingOccurrenceId.Create(day.Id)))
            })
            .Select(day => WithItsAgreedSlot(day, enrollment.EnrolledAt, mayDecline, now))
            .Select(day => day with
            {
                AffectedByDeparture = canLeave && day.DeclinedAt is null
                    && (day.NeedsReplacement || (day.InterruptedStart ?? day.StartsAt) > now)
            })];

        // Only what they still expect to attend keeps an enrollment active (ADR 0196).
        List<EnrollmentOccurrenceDto> expected = [.. occurrences.Where(occurrence => occurrence.DeclinedAt is null)];
        List<EnrollmentOccurrenceDto> scheduled = [.. expected.Where(occurrence => !occurrence.Postponed)];

        // A break keeps the seat, so the enrollment stays active and may still be left. It only
        // takes away the way in, the reminder and the reply for the occurrences missed (ADR 0199).
        List<EnrollmentOccurrenceDto> attended = [.. scheduled.Where(occurrence => !occurrence.OnBreak)];
        TrainingOccurrenceId[] yetToBegin = [.. session.Occurrences
            .Where(day => day.InterruptedStart is null && (day.NeedsReplacement || day.StartsAt > now))
            .Select(day => TrainingOccurrenceId.Create(day.Id))];
        var lastBreak = enrollment.BreaksTaken.LastOrDefault();
        var takesBreaks = mayDecline && lastBreak?.StatusWith(yetToBegin).IsOpen != true;
        var breakable = takesBreaks ? BreakableIn(scheduled, begun, now) : [];
        var firstStart = attended.Min(day => (DateTimeOffset?)day.StartsAt);
        var eligible = status == EnrollmentStatus.Confirmed && sessionStatus == TrainingSessionStatus.Published
            && !begun && firstStart > now
            && firstStart == occurrences.Where(day => !day.Postponed).Min(day => (DateTimeOffset?)day.StartsAt)
            && firstStart <= now + EnrollmentDomainService.ReconfirmationLeadTime;
        var replied = eligible && enrollment.ReconfirmedScheduleId == session.FirstScheduleId;
        var lastScheduledEnd = scheduled.Max(occurrence => (DateTimeOffset?)occurrence.EndsAt);
        var active = status.IsActiveAt(sessionStatus, lastScheduledEnd, now);

        if (enrollment.AbsenceStatuses.Count > 0)
        {
            for (var index = 0; index < occurrences.Count; index++)
            {
                var day = occurrences[index];
                if (enrollment.AbsenceStatuses.TryGetValue(day.Id, out var report)
                    && !ParticipantRetention.AttendanceExpired(day.EndsAt, null, now))
                {
                    occurrences[index] = day with { AbsenceStatus = report };
                }
            }
        }

        return enrollment with
        {
            IsActive = active,
            CanLeave = canLeave,
            CanTransfer = status == EnrollmentStatus.Confirmed && sessionStatus == TrainingSessionStatus.Published
                && !begun && session.OpensAt <= now && now < session.ClosesAt,
            Reconfirmed = replied,
            ReconfirmationScheduleId = eligible && !replied ? session.FirstScheduleId : null,
            AwaitsNewDates = status.AwaitsNewDatesAt(sessionStatus, lastScheduledEnd, scheduled.Count < expected.Count, now),
            ParticipationBreak = lastBreak?.ToDto(yetToBegin,
                attended.Select(day => (TrainingOccurrenceId.Create(day.Id), day.StartsAt))),
            CanRequestBreak = breakable.Count > 0,
            CanReturnFromBreak = mayDecline
                && enrollment.BreaksTaken.Any(taken => taken.StatusWith(yetToBegin) == ParticipationBreakStatus.Approved),
            FullRefundDue = enrollment.FullRefundDue ?? refund?.FullRefundDue,
            WithdrawalRefund = status == EnrollmentStatus.Confirmed && sessionStatus == TrainingSessionStatus.Published && !begun
                ? WithdrawalRefundOf(enrollment, session, now)
                : null,
            PartialRefundDue = refund?.PartialRefundDue,
            RefundPending = refund?.RefundPending ?? false,
            ExclusionRefundDue = exclusionRefund,
            RefusedByTrainerId = enrollment.RefusedAt.HasValue && reachableTrainers.Contains(session.TrainerId)
                ? session.TrainerId
                : null,
            Session = session with
            {
                // A place an occurrence moved to is read as the usual one is: by whoever sits in it.
                Occurrences = [.. occurrences.Select(occurrence => occurrence with
                {
                    CanTakeBreak = breakable.Contains(occurrence.Id),
                    Access = active && !occurrence.Postponed && occurrence.DeclinedAt is null && !occurrence.OnBreak && enrollment.Status == EnrollmentStatus.Confirmed.Name
                        && occurrence.Seat == DeliveryChoice.Onsite.Name ? occurrence.Access : null
                })],
                // Whoever enrolled since never expected these classes.
                CanceledOccurrences = [.. session.CanceledOccurrences.Where(day => enrollment.EnrolledAt <= day.CanceledAt)],
                Access = active
                    ? SessionAccess.For(enrollment.Status, [.. attended
                        .Where(occurrence => !occurrence.VenueChanged || occurrence.Seat == DeliveryChoice.Remote.Name)
                        .Select(occurrence => occurrence.Seat!).Distinct()], session.EveryAccess)
                    : null,
                EveryAccess = null
            }
        };
    }

    // What EnrollmentDomainService.Withdraw would settle now, on the session's dates and not on those
    // the participant still attends: a class declined moves no deadline (ADR 0227).
    private static WithdrawalRefundDto? WithdrawalRefundOf(EnrollmentDto enrollment, EnrollmentSessionDto session, DateTimeOffset now)
    {
        var agreed = enrollment.AgreedPrice.AmountIncludingVat;
        if (agreed == 0)
        {
            return null;
        }

        if (enrollment.RefundLostByTransfer)
        {
            return new WithdrawalRefundDto(null, null, LostByTransfer: true);
        }

        var firstStart = session.Occurrences.Where(day => !day.Postponed).Min(day => (DateTimeOffset?)day.StartsAt);

        return new WithdrawalRefundDto(
            Enrollment.IsBeforeRefundDeadline(firstStart, now) ? agreed : null,
            Enrollment.RefundDeadlineOf(firstStart),
            LostByTransfer: false);
    }

    // What a new break may cover: every class still ahead but the last, which is left to come back
    // for, and never the participant's first one. EnrollmentDomainService.RequestBreak decides.
    private static HashSet<Guid> BreakableIn(IEnumerable<EnrollmentOccurrenceDto> scheduled, bool begun, DateTimeOffset now) =>
    [
        .. scheduled.OrderBy(day => day.StartsAt).Skip(begun ? 0 : 1)
            .Where(day => day.InterruptedStart is null && day.StartsAt > now)
            .SkipLast(1)
            .Select(day => day.Id)
    ];

    // What the participant agreed to and lost, and whether they may still answer the new start: the
    // rule EnrollmentDomainService.DeclineOccurrence holds (ADR 0196).
    private static EnrollmentOccurrenceDto WithItsAgreedSlot(
        EnrollmentOccurrenceDto day, DateTimeOffset enrolledAt, bool mayDecline, DateTimeOffset now)
    {
        return day.Schedule is null || OccurrenceReschedule.SlotLeftSince(enrolledAt, day.Moves, day.Schedule) is not { } agreed
            ? day
            : day with
            {
                AgreedStart = agreed.StartsAt,
                AgreedEnd = agreed.EndsAt,
                CanDecline = mayDecline && day.DeclinedAt is null && !day.Postponed && day.InterruptedStart is null && now < day.StartsAt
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
