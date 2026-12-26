using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// The survey reminder ledger over Scheduling's own tables (ADR 0221).
/// </summary>
public sealed class FeedbackReminderLedger(SchedulingDbContext schedulingDbContext) : IFeedbackReminderLedger
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DueFeedbackReminder>> GetDueAsync(
        DateTimeOffset now, DateTimeOffset until, int count, CancellationToken cancellationToken = default)
    {
        var due =
            from survey in schedulingDbContext.FeedbackSurveys
            where survey.ClosesAt > now && survey.ClosesAt <= until
                  && !schedulingDbContext.FeedbackReminders.Any(line => line.FeedbackSurveyId == survey.Id)
            join session in schedulingDbContext.TrainingSessions on survey.TrainingSessionId equals session.Id
            orderby survey.ClosesAt, survey.Id
            select new { SurveyId = survey.Id, SessionId = session.Id, session.TrainingId };

        var rows = await due.AsNoTracking().Take(count).ToListAsync(cancellationToken).ConfigureAwait(false);

        return rows.ConvertAll(row => new DueFeedbackReminder(row.SurveyId.Value, row.SessionId.Value, row.TrainingId.Value));
    }

    /// <inheritdoc />
    public void Record(DueFeedbackReminder reminder, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reminder);

        schedulingDbContext.FeedbackReminders.Add(new FeedbackReminder(FeedbackSurveyId.Create(reminder.FeedbackSurveyId), now));
    }
}
