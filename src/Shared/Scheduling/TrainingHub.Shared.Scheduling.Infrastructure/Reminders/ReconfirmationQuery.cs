using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>Uses the same eligibility filter when staging and when delivering an invitation.</summary>
public sealed class ReconfirmationQuery(SchedulingDbContext context) : IReconfirmationInvitations, IReconfirmationQuery
{
    private sealed class Candidate
    {
        public required Enrollment Enrollment { get; init; }
        public required TrainingSession Session { get; init; }
    }

    private IQueryable<Candidate> Pending(DateTimeOffset now)
    {
        var until = now + EnrollmentDomainService.ReconfirmationLeadTime;
        return from session in context.TrainingSessions
               where session.Status == TrainingSessionStatus.Published
                     && session.Occurrences.Any(day => day.PostponedAt == null && day.Schedule.StartsAt <= until)
                     && !session.Occurrences.Any(day => day.PostponedAt == null && day.Schedule.StartsAt <= now)
               join enrollment in context.Enrollments on session.Id equals enrollment.TrainingSessionId
               where enrollment.Status == EnrollmentStatus.Confirmed && enrollment.ReconfirmedScheduleId != session.FirstScheduleId
               select new Candidate { Enrollment = enrollment, Session = session };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<(Enrollment Enrollment, TrainingSession Session)>> GetDueAsync(
        DateTimeOffset now, int count, CancellationToken cancellationToken)
    {
        var due = await Pending(now)
            .Where(item => item.Enrollment.InvitedScheduleId != item.Session.FirstScheduleId)
            .OrderBy(item => item.Enrollment.Id)
            .Take(count)
            .ToListAsync(cancellationToken);

        return due.ConvertAll(item => (item.Enrollment, item.Session));
    }

    /// <inheritdoc />
    public async Task<ReconfirmationDto?> FindAsync(Guid enrollmentId, Guid firstScheduleId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var id = EnrollmentId.Create(enrollmentId);
        var revision = FirstScheduleId.Create(firstScheduleId);
        var item = await Pending(now).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Enrollment.Id == id && row.Session.FirstScheduleId == revision
                && row.Enrollment.InvitedScheduleId == revision, cancellationToken);

        return item?.Session.FirstScheduledStart is { } start
            && !item.Session.Occurrences.Any(day => day.Schedule.StartsAt == start
                && item.Enrollment.SeatExpectedOn(day.Id) is null)
            && !item.Session.Occurrences.Any(day => !day.NeedsReplacement && day.InterruptedStart <= now)
            ? new ReconfirmationDto(item.Enrollment.Participant.Value, item.Enrollment.AgreedTitle?.Value, start)
            : null;
    }
}
