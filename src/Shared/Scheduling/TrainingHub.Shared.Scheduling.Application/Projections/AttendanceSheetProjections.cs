using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The attendance sheet of an occurrence as its trainer reads it, for both stacks.
/// </summary>
/// <remarks>
/// The sheet knows its entries by enrollment; whose account each enrollment is, and the name the
/// account states, are read now and in one batch, never copied onto the sheet (ADR 0126).
/// </remarks>
public static class AttendanceSheetProjections
{
    /// <summary>The enrollments of other sessions the sheet names, whose participants make up a class there (ADR 0200).</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>Their identifiers.</returns>
    public static List<EnrollmentId> Guests(this AttendanceSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        return [.. sheet.Entries.Where(entry => entry.IsGuest).Select(entry => entry.EnrollmentId)];
    }

    /// <summary>
    /// Names each entry of a sheet.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="enrollments">The enrollments of the sheet's session and those of its guests, which say whose each seat is.</param>
    /// <param name="history">Sheets from the same session for an eligible absence.</param>
    /// <param name="accountNames">Where the names live.</param>
    /// <param name="now">The instant used to determine whether recording is open.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sheet, each entry named, in the order the sheet keeps them.</returns>
    public static async Task<AttendanceSheetDto> ToDtoAsync(
        this AttendanceSheet sheet,
        IReadOnlyCollection<Enrollment> enrollments,
        IReadOnlyCollection<AttendanceSheet> history,
        IAccountNameStore accountNames,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(enrollments);
        ArgumentNullException.ThrowIfNull(accountNames);

        var prompts = sheet.SecondAbsences(history, now);
        var confirmed = enrollments.Where(enrollment => enrollment.Status == EnrollmentStatus.Confirmed)
            .Select(enrollment => enrollment.Id).ToHashSet();
        var notesExpired = ParticipantRetention.EvaluationExpired(sheet.Schedule.EndsAt, sheet.Outcome, now);
        IReadOnlyCollection<AttendanceEntry> entries = ParticipantRetention.AttendanceExpired(
            sheet.Schedule.EndsAt, sheet.Outcome, now) ? [] : sheet.Entries;
        Enrollment[] onBreak = ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now)
            ? []
            : [.. enrollments.Where(enrollment => enrollment.IsOnBreakFor(sheet.TrainingOccurrenceId)
                && !enrollment.HasDeclined(sheet.TrainingOccurrenceId))];
        var participants = enrollments.ToDictionary(enrollment => enrollment.Id, enrollment => enrollment.Participant.Value);
        var names = await accountNames.FindManyAsync(
            [.. entries.Where(entry => participants.ContainsKey(entry.EnrollmentId))
                .Select(entry => participants[entry.EnrollmentId])
                .Concat(onBreak.Select(enrollment => enrollment.Participant.Value)).Distinct()],
            cancellationToken);

        return new AttendanceSheetDto
        {
            TrainingSessionId = sheet.TrainingSessionId.Value,
            TrainingOccurrenceId = sheet.TrainingOccurrenceId.Value,
            StartsAt = sheet.Schedule.StartsAt,
            EndsAt = sheet.Schedule.EndsAt,
            CanRecord = AttendanceMark.CanRecord(sheet.Schedule, sheet.Outcome, now),
            RecordingClosesAt = sheet.RecordingClosesAt,
            OnBreak = [.. onBreak.Select(enrollment =>
            {
                var name = names.GetValueOrDefault(enrollment.Participant.Value);
                return new ParticipantOnBreakDto(enrollment.Id.Value, name?.Firstname, name?.Lastname);
            })],
            Entries =
            [
                .. entries.Select(entry =>
                {
                    var name = participants.TryGetValue(entry.EnrollmentId, out var account)
                               && names.TryGetValue(account, out var found)
                        ? found
                        : null;

                    return new AttendanceEntryDto
                    {
                        EnrollmentId = entry.EnrollmentId.Value,
                        Firstname = name?.Firstname,
                        Lastname = name?.Lastname,
                        Seat = entry.Seat.Name,
                        IsGuest = entry.IsGuest,
                        IsMarkLocked = entry.IsMarkLocked,
                        OfferSupport = confirmed.Contains(entry.EnrollmentId) && prompts.Contains(entry.EnrollmentId),
                        Times = ToTimes(entry.Times),
                        AttendedMinutes = entry.AttendedMinutes(sheet.Schedule, sheet.Outcome),
                        Mark = entry.Mark.Name,
                        Corrections = [.. entry.Corrections.Select(change => new AttendanceCorrectionDto
                        {
                            PreviousMark = change.PreviousMark.Name,
                            NewMark = change.NewMark.Name,
                            IsAdministrative = change.IsAdministrative,
                            CorrectedAt = change.CorrectedAt
                        })],
                        Observations = notesExpired ? [] : [.. entry.Observations.Select(note => new AttendanceObservationDto
                        {
                            Text = note.Text,
                            RecordedAt = note.RecordedAt
                        })]
                    };
                })
            ],
            Outcome = sheet.Outcome is null
                ? null
                : new OccurrenceOutcomeDto
                {
                    Kind = sheet.Outcome.Kind,
                    TaughtMinutes = sheet.Outcome.TaughtMinutes,
                    RecordedAt = sheet.Outcome.RecordedAt,
                    Cause = sheet.Outcome.Cause?.Name,
                    Note = notesExpired ? null : sheet.Outcome.Note?.Value
                }
        };
    }

    internal static List<AttendanceTimeDto> ToTimes(IReadOnlyList<AttendanceTime> times)
        => [.. times.Select(time => new AttendanceTimeDto
        {
            Visits = [.. time.Visits.Select(ToInterval)],
            Breaks = time.Breaks?.Select(ToInterval).ToList(),
            ActualEnd = time.ActualEnd,
            RecordedAt = time.RecordedAt,
            ScheduledStart = time.Schedule.StartsAt,
            IsAdministrative = time.Reason is not null
        })];

    private static AttendanceIntervalDto ToInterval(AttendanceInterval interval)
        => new() { From = interval.From, Until = interval.Until };
}
