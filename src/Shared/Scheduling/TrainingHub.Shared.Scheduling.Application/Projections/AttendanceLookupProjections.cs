using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Pages after matching a recorded mark so neither counts nor results disclose other accounts.</summary>
public static class AttendanceLookupProjections
{
    /// <summary>Intersects each batch of namesakes with the participants who have a recorded mark.</summary>
    public static async Task<PagedResult<AttendanceParticipantDto>> SearchParticipantsAsync(
        string firstname,
        string lastname,
        PageRequest paging,
        IAccountSearch accounts,
        DateTimeOffset now,
        Func<IReadOnlyCollection<UserId>, CancellationToken, IAsyncEnumerable<RecordedAttendance>> read,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(read);
        var page = new StreamingPage<AttendanceParticipantDto>(paging);
        await foreach (var batch in Namesakes.FindAsync(firstname, lastname, accounts.FindByNameAsync, cancellationToken))
        {
            var participants = batch.Select(account => UserId.Create(account.UserId)).ToArray();
            var recorded = new HashSet<Guid>();
            await foreach (var row in read(participants, cancellationToken))
            {
                if (ParticipantRetention.AttendanceExpired(row.Schedule.EndsAt, row.Outcome, now))
                {
                    continue;
                }

                recorded.Add(row.Participant.Value);
                if (recorded.Count == batch.Count)
                {
                    break;
                }
            }

            foreach (var account in batch.Where(account => recorded.Contains(account.UserId)))
            {
                page.Include(new AttendanceParticipantDto
                {
                    ParticipantId = account.UserId,
                    Firstname = account.Firstname,
                    Lastname = account.Lastname,
                    Email = account.Email
                });
            }
        }

        return page.ToPagedResult();
    }

    /// <summary>Resolves titles in one catalog read limited to the requested page.</summary>
    public static async Task<PagedResult<ParticipantMarkDto>> ToParticipantMarksAsync(
        this IAsyncEnumerable<RecordedAttendance> marks,
        PageRequest paging,
        Guid participantId,
        IAccountSearch accounts,
        ITrainingTitleQuery trainingTitles,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(trainingTitles);
        ArgumentNullException.ThrowIfNull(accounts);
        if (!await accounts.ExistsAsync(participantId, cancellationToken))
        {
            return new PagedResult<ParticipantMarkDto>([], paging.Page, paging.PageSize, 0);
        }

        var page = new StreamingPage<RecordedAttendance>(paging);
        await foreach (var mark in marks.WithCancellation(cancellationToken))
        {
            if (!ParticipantRetention.AttendanceExpired(mark.Schedule.EndsAt, mark.Outcome, now))
            {
                page.Include(mark);
            }
        }

        var pageResult = page.ToPagedResult();
        var titles = await trainingTitles.FindTitlesAsync(
            [.. pageResult.Items.Select(mark => mark.TrainingId.Value).Distinct()], cancellationToken);

        return pageResult.Map(mark => new ParticipantMarkDto
        {
            TrainingOccurrenceId = mark.TrainingOccurrenceId.Value,
            EnrollmentId = mark.EnrollmentId.Value,
            TrainingTitle = titles.GetValueOrDefault(mark.TrainingId.Value),
            StartsAt = mark.Schedule.StartsAt,
            EndsAt = mark.Schedule.EndsAt,
            Times = AttendanceSheetProjections.ToTimes(mark.Times),
            AttendedMinutes = mark.AttendedMinutes,
            Mark = mark.Mark.Name,
            CanCorrect = AttendanceMark.CanCorrectAsAdministrator(mark.Schedule, mark.Outcome, now)
        });
    }

    /// <summary>Page eligible occurrences after reading the outcome document and resolve titles in one call.</summary>
    public static async Task<PagedResult<TeachingTimeDto>> ToTeachingTimesAsync(
        this IAsyncEnumerable<RecordedTeaching> days, PageRequest paging, ITrainingTitleQuery trainingTitles,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(trainingTitles);
        var page = new StreamingPage<RecordedTeaching>(paging);
        await foreach (var day in days.WithCancellation(cancellationToken))
        {
            page.Include(day);
        }

        var pageResult = page.ToPagedResult();
        var titles = await trainingTitles.FindTitlesAsync(
            [.. pageResult.Items.Select(day => day.TrainingId.Value).Distinct()], cancellationToken);
        return pageResult.Map(day => new TeachingTimeDto
        {
            TrainingOccurrenceId = day.OccurrenceId.Value,
            TrainingSessionId = day.SessionId.Value,
            TrainingTitle = titles.GetValueOrDefault(day.TrainingId.Value),
            StartsAt = day.Schedule.StartsAt,
            EndsAt = day.Schedule.EndsAt,
            Kind = day.Kind,
            TaughtMinutes = day.TaughtMinutes
        });
    }
}
