using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>What a make-up says once its class, the sheet of that class and the hour are read with it (ADR 0200).</summary>
public static class MakeUpProjections
{
    /// <summary>Describes a make-up to its participant.</summary>
    /// <param name="makeUp">The make-up.</param>
    /// <param name="enrollment">The status of their enrollment, without which no way in is given.</param>
    /// <param name="host">The session of the class it names, or <see langword="null"/> once that is gone.</param>
    /// <param name="sheet">The sheet of that class, if one was opened.</param>
    /// <param name="now">The instant of the reading.</param>
    /// <returns>The make-up, with a way in only while its place is held and its class has not ended.</returns>
    public static MakeUpDto ToDto(
        this MakeUp makeUp, EnrollmentStatus enrollment, TrainingSession? host, AttendanceSheet? sheet, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);
        ArgumentNullException.ThrowIfNull(enrollment);

        var day = host?.Occurrences.SingleOrDefault(candidate => candidate.Id == makeUp.Host!.TrainingOccurrenceId);
        var retained = sheet is not null && !ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now);
        var attended = retained && sheet!.Entries.Any(entry => entry.EnrollmentId == makeUp.EnrollmentId && entry.MakesUp(sheet.Outcome));
        var missed = !attended && makeUp.Status == MakeUpStatus.Booked && sheet?.Outcome is not null;
        var spent = missed ? makeUp.SpentOnceMissed : makeUp.SpentProposals.At(makeUp, host, now);
        var status = missed ? MakeUpStatus.Missed : StatusAt(makeUp, spent, now);
        var holdsAPlace = status == MakeUpStatus.Booked && !attended && host?.Status == TrainingSessionStatus.Published && day is not null;

        return new MakeUpDto
        {
            Id = makeUp.Id.Value,
            MissedOccurrenceId = makeUp.MissedOccurrenceId.Value,
            Status = status.Name,
            RequestedAt = makeUp.RequestedAt,
            ClosesAt = makeUp.ClosesAt,
            ConfirmBy = makeUp.ConfirmBy,
            Class = makeUp.ToClassDto(host, day),
            Reopened = makeUp.ReopenedAt is not null,
            Seat = SeatAt(makeUp, now),
            ProposalsLeft = spent.Left,
            Access = holdsAPlace && !day!.AwaitsNewDate && day.Schedule.EndsAt > now
                ? SessionAccess.For(enrollment.Name, [makeUp.Seat!.Name], SessionAccess.Of(host!.Delivery?.At(day.ReplacementVenue)))
                : null,
            Attended = attended,
            CanCancel = status == MakeUpStatus.Requested || status == MakeUpStatus.Proposed
                || (holdsAPlace && day!.InterruptedStart is null && (day.AwaitsNewDate || day.Schedule.StartsAt > now))
        };
    }

    /// <summary>Describes a make-up to the trainer who answers it, without the participant's name or the training's title.</summary>
    /// <param name="makeUp">The make-up.</param>
    /// <param name="missed">The session the class was missed in, or <see langword="null"/> once that is gone.</param>
    /// <param name="host">The session of the class it names, or <see langword="null"/> once that is gone.</param>
    /// <param name="now">The instant of the reading.</param>
    /// <returns>The make-up. It says nothing of why the class was missed.</returns>
    public static MakeUpRequestDto ToRequestDto(this MakeUp makeUp, TrainingSession? missed, TrainingSession? host, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);

        var spent = makeUp.SpentProposals.At(makeUp, host, now);
        var status = StatusAt(makeUp, spent, now);
        var position = missed?.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToList()
            .FindIndex(day => day.Id == makeUp.MissedOccurrenceId);

        return new MakeUpRequestDto
        {
            Id = makeUp.Id.Value,
            TrainingId = makeUp.TrainingId.Value,
            Status = status.Name,
            MissedStart = makeUp.MissedStart,
            MissedNumber = position >= 0 ? position + 1 : null,
            RequestedAt = makeUp.RequestedAt,
            ClosesAt = makeUp.ClosesAt,
            ConfirmBy = makeUp.ConfirmBy,
            Class = makeUp.ToClassDto(host, host?.Occurrences.SingleOrDefault(day => day.Id == makeUp.Host!.TrainingOccurrenceId)),
            Reopened = makeUp.ReopenedAt is not null,
            Seat = SeatAt(makeUp, now),
            ProposalsLeft = spent.Left
        };
    }

    /// <summary>Describes one class without its address or its remote room.</summary>
    /// <param name="day">The class.</param>
    /// <param name="sessionId">Its session.</param>
    /// <param name="delivery">How that session is delivered.</param>
    /// <returns>The class.</returns>
    public static MakeUpClassDto ToClassDto(this TrainingOccurrence day, TrainingSessionId sessionId, DeliveryConfiguration? delivery)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(sessionId);

        return new MakeUpClassDto
        {
            TrainingSessionId = sessionId.Value,
            TrainingOccurrenceId = day.Id.Value,
            StartsAt = day.Schedule.StartsAt,
            EndsAt = day.Schedule.EndsAt,
            Mode = delivery?.Mode.Name,
            City = delivery?.At(day.ReplacementVenue).Location?.Address.City,
            AwaitsNewDate = day.AwaitsNewDate
        };
    }

    /// <summary>
    /// Adds what an enrollment did about its absences: each make-up, the absences reported in
    /// time that it may still ask to make up (ADR 0207) with one of their three proposals left, and how many
    /// it caught up on. The absences themselves stay counted.
    /// </summary>
    /// <param name="enrollment">The enrollment, whose participation is already counted.</param>
    /// <param name="makeUps">Its make-ups.</param>
    /// <param name="sheets">The sheets of its own session.</param>
    /// <param name="now">The instant of the reading.</param>
    /// <returns>The enrollment.</returns>
    public static EnrollmentDto WithMakeUps(
        this EnrollmentDto enrollment, IReadOnlyList<MakeUpDto> makeUps, IReadOnlyCollection<AttendanceSheet> sheets, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(makeUps);
        ArgumentNullException.ThrowIfNull(sheets);

        var closed = makeUps.Where(makeUp => makeUp.Attended || makeUp.CanCancel || makeUp.Status == MakeUpStatus.Booked.Name
                || makeUp.ProposalsLeft == 0)
            .Select(makeUp => makeUp.MissedOccurrenceId).ToHashSet();
        List<MakeUpOpportunityDto> open = enrollment.Status != EnrollmentStatus.Confirmed.Name
            ? []
            : [.. sheets
                .Where(sheet => sheet is { Outcome.SaysTheOccurrenceWasGiven: true } && now < sheet.Schedule.StartsAt + MakeUp.Window
                    && !closed.Contains(sheet.TrainingOccurrenceId.Value)
                    && enrollment.AbsenceStatuses.ContainsKey(sheet.TrainingOccurrenceId.Value)
                    && sheet.Entries.Any(entry => entry.EnrollmentId.Value == enrollment.Id && !entry.IsGuest && entry.Mark == AttendanceMark.Absent))
                .OrderBy(sheet => sheet.Schedule.StartsAt)
                .Select(sheet => new MakeUpOpportunityDto(
                    sheet.TrainingOccurrenceId.Value, sheet.Schedule.StartsAt, sheet.Schedule.StartsAt + MakeUp.Window))];

        return enrollment with
        {
            MakeUps = makeUps,
            MakeUpOpportunities = open,
            Participation = enrollment.Participation is { } counted
                ? counted with
                {
                    // Only an absence still counted is made up: a mark corrected since leaves nothing to add (#330).
                    MadeUp = makeUps.Where(makeUp => makeUp.Attended && sheets.Any(sheet =>
                            sheet.TrainingOccurrenceId.Value == makeUp.MissedOccurrenceId
                            && !ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now)
                            && sheet.Entries.Any(entry => entry.EnrollmentId.Value == enrollment.Id && entry.Mark == AttendanceMark.Absent)))
                        .Select(makeUp => makeUp.MissedOccurrenceId).Distinct().Count()
                }
                : null
        };
    }

    // The third proposal nobody answered closes the request, before anybody writes it (ADR 0211).
    private static MakeUpStatus StatusAt(MakeUp makeUp, SpentProposals spent, DateTimeOffset now)
        => makeUp.Status.HasLapsed(makeUp.ConfirmBy, now) && spent.Left == 0
            ? MakeUpStatus.Closed
            : makeUp.Status.At(makeUp.ConfirmBy, makeUp.ClosesAt, now);

    // A place nobody confirmed in time is no longer theirs, whether or not it was given back already.
    private static string? SeatAt(MakeUp makeUp, DateTimeOffset now)
        => makeUp.Status.HasLapsed(makeUp.ConfirmBy, now) ? null : makeUp.Seat?.Name;

    private static MakeUpClassDto? ToClassDto(this MakeUp makeUp, TrainingSession? host, TrainingOccurrence? day)
    {
        if (makeUp.Host is not { } named)
        {
            return null;
        }

        // A wish follows its class. Anything already answered, or left unanswered, keeps its date.
        var isAWish = makeUp.Status == MakeUpStatus.Requested && makeUp.ReopenedAt is null && makeUp.ConfirmBy is null;
        var described = day?.ToClassDto(named.TrainingSessionId, host!.Delivery) ?? new MakeUpClassDto
        {
            TrainingSessionId = named.TrainingSessionId.Value,
            TrainingOccurrenceId = named.TrainingOccurrenceId.Value,
            StartsAt = named.StartsAt
        };

        return isAWish ? described : described with
        {
            StartsAt = named.StartsAt,
            EndsAt = described.StartsAt == named.StartsAt ? described.EndsAt : null
        };
    }
}
