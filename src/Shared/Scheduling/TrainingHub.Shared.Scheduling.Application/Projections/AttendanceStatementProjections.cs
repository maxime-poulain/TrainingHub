using System.Security.Cryptography;
using System.Text.Json;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Both stacks issue the same statement after checking ownership and enrollment retention.</summary>
public static class AttendanceStatementProjections
{
    /// <summary>Avoid reading sheets before any occurrence could have been given.</summary>
    public static bool CanHaveStatement(this EnrollmentDto enrollment, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        return enrollment.Status is "Confirmed" or "Canceled" or "Excluded" or "Left"
               && enrollment.Session is { } session
               && !string.IsNullOrWhiteSpace(enrollment.AgreedTitle ?? session.TrainingTitle)
               && session.Occurrences.Any(day => day.EndsAt <= now);
    }

    /// <summary>Use only this participant's retained, current marks on explicitly given occurrences.</summary>
    public static async Task<EnrollmentDto> WithStatementAsync(this EnrollmentDto enrollment,
        IReadOnlyCollection<AttendanceSheet> sheets, IAccountNameStore names, Guid participantId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(names);

        var title = enrollment.AgreedTitle ?? enrollment.Session?.TrainingTitle;
        if (string.IsNullOrWhiteSpace(title))
        {
            return enrollment;
        }

        var evidence = sheets
            .Where(sheet => sheet.TrainingSessionId.Value == enrollment.TrainingSessionId
                            && sheet.Outcome?.Kind == OccurrenceOutcome.GivenName
                            && !ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now))
            .OrderBy(sheet => sheet.Schedule.StartsAt)
            .ThenBy(sheet => sheet.TrainingOccurrenceId.Value)
            .SelectMany(sheet => sheet.Entries
                .Where(entry => entry.EnrollmentId.Value == enrollment.Id
                                && (entry.Mark == AttendanceMark.Present || entry.Mark == AttendanceMark.Late))
                .Select(entry => new
                {
                    Occurrence = sheet.TrainingOccurrenceId.Value,
                    StartsAt = sheet.Schedule.StartsAt.ToUniversalTime(),
                    Mark = entry.Mark.Name,
                    AttendedMinutes = entry.AttendedMinutes(sheet.Schedule, sheet.Outcome),
                    TimeRevision = entry.Times.Count,
                    Changes = entry.Corrections.Count
                }))
            .ToArray();

        if (evidence.Length == 0
            || await names.FindAsync(participantId, cancellationToken) is not { } name
            || string.IsNullOrWhiteSpace(name.Firstname)
            || string.IsNullOrWhiteSpace(name.Lastname))
        {
            return enrollment;
        }

        // Reissuing unchanged evidence keeps the same reference. A correction back to the original
        // mark still changes it. Neither the issuance instant nor private remarks affect the reference.
        var participant = $"{name.Firstname.Trim()} {name.Lastname.Trim()}";
        var content = JsonSerializer.SerializeToUtf8Bytes(new { enrollment.Id, participant, title, evidence });
        var statement = new AttendanceStatementDto
        {
            ParticipantName = participant,
            TrainingTitle = title,
            Revision = Convert.ToHexString(SHA256.HashData(content).AsSpan(0, 12)),
            IssuedAt = now,
            Occurrences =
            [
                .. evidence.Select(day => new AttestedOccurrenceDto
                {
                    StartsAt = day.StartsAt,
                    Mark = day.Mark,
                    AttendedMinutes = day.AttendedMinutes
                })
            ]
        };
        return enrollment with { Statement = statement };
    }
}
