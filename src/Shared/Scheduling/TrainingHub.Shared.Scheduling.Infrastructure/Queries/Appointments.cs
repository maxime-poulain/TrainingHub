using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Read the effective seat and actual assignment on each dated occurrence.</summary>
internal static class Appointments
{
    internal static IQueryable<Enrollment> Confirmed(SchedulingDbContext context) =>
        context.Enrollments.AsNoTracking().Where(seat => seat.Status == EnrollmentStatus.Confirmed);

    internal static IQueryable<TrainingSession> Published(SchedulingDbContext context) =>
        context.TrainingSessions.AsNoTracking().Where(session => session.Status == TrainingSessionStatus.Published);

    internal static async Task<List<(UserId Member, MemberAppointment Appointment)>> AttendanceAsync(
        IQueryable<TrainingSession> sessions, IQueryable<Enrollment> seats, CancellationToken cancellationToken)
    {
        var rows = await (from session in sessions
                          join seat in seats on session.Id equals seat.TrainingSessionId
                          from day in session.Occurrences
                          where day.PostponedAt == null
                          select new
                          {
                              seat.Participant,
                              seat.Seat,
                              Day = day,
                              session.Delivery,
                              Declined = EF.Property<List<DeclinedOccurrence>>(seat, EnrollmentConfiguration.DeclinedOccurrencesField),
                              Changes = EF.Property<List<OccurrenceSeatChange>>(seat, EnrollmentConfiguration.SeatChangesField)
                          }).ToListAsync(cancellationToken);

        // A declined occurrence takes its former holder nowhere (ADR 0196).
        return [.. rows.Where(row => !row.Declined.Exists(declined => declined.TrainingOccurrenceId == row.Day.Id))
            .Select(row => (row.Participant, At(row.Day, row.Delivery,
                OccurrenceSeatChange.SeatOn(row.Changes, row.Day.Id, row.Seat) == DeliveryChoice.Onsite)))];
    }

    /// <summary>The places members hold for one class of a session they are not enrolled in (ADR 0200).</summary>
    internal static IQueryable<BookedGuest> Guests(SchedulingDbContext context) =>
        from makeUp in context.MakeUps.AsNoTracking()
        where makeUp.Status == MakeUpStatus.Booked
        join enrollment in Confirmed(context) on makeUp.EnrollmentId equals enrollment.Id
        join session in Published(context) on makeUp.Host!.TrainingSessionId equals session.Id
        from day in session.Occurrences
        where day.Id == makeUp.Host!.TrainingOccurrenceId
        select new BookedGuest
        {
            Enrollment = enrollment,
            Seat = makeUp.Seat!,
            BookedAt = makeUp.BookedAt!.Value,
            Session = session,
            Day = day
        };

    internal static async Task<List<(UserId Member, MemberAppointment Appointment)>> GuestAttendanceAsync(
        IQueryable<BookedGuest> guests, CancellationToken cancellationToken)
    {
        var rows = await guests.Where(guest => guest.Day.PostponedAt == null)
            .Select(guest => new { guest.Enrollment.Participant, guest.Seat, guest.Day, guest.Session.Delivery })
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(row => (row.Participant, At(row.Day, row.Delivery, row.Seat == DeliveryChoice.Onsite)));
    }

    internal static async Task<List<(TrainerId Trainer, MemberAppointment Appointment)>> TeachingAsync(
        IQueryable<TrainingSession> sessions, TrainerId? trainer, CancellationToken cancellationToken)
    {
        var rows = await (from session in sessions
                          from day in session.Occurrences
                          where day.PostponedAt == null && (trainer == null || day.ReplacementTrainerId == trainer
                              || (day.ReplacementTrainerId == null && session.TrainerId == trainer))
                          select new { session.TrainerId, Day = day, session.Delivery })
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(row => (row.Day.ReplacementTrainerId ?? row.TrainerId, At(row.Day, row.Delivery, onsite: true)));
    }

    // An occurrence held elsewhere takes its members and its trainer there (ADR 0195).
    private static MemberAppointment At(TrainingOccurrence day, DeliveryConfiguration? delivery, bool onsite) =>
        StoredValue.Read(MemberAppointment.Create(day.Schedule, onsite ? delivery?.At(day.ReplacementVenue).Location : null), "Schedule");
}

/// <summary>A place held for one class by a member of another session (ADR 0200).</summary>
internal sealed class BookedGuest
{
    /// <summary>The enrollment marked absent, in the member's own session.</summary>
    public required Enrollment Enrollment { get; init; }

    /// <summary>The seat held for that class.</summary>
    public required DeliveryChoice Seat { get; init; }

    /// <summary>When it was confirmed.</summary>
    public required DateTimeOffset BookedAt { get; init; }

    /// <summary>The session that welcomes them.</summary>
    public required TrainingSession Session { get; init; }

    /// <summary>The class.</summary>
    public required TrainingOccurrence Day { get; init; }
}
