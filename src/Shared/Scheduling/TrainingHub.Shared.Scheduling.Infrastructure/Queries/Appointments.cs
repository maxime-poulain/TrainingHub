using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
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
                              day.Id,
                              day.Schedule,
                              session.Delivery,
                              Changes = EF.Property<List<OccurrenceSeatChange>>(seat, EnrollmentConfiguration.SeatChangesField)
                          }).ToListAsync(cancellationToken);

        return rows.ConvertAll(row => (row.Participant, At(row.Schedule,
            OccurrenceSeatChange.SeatOn(row.Changes, row.Id, row.Seat) == DeliveryChoice.Onsite
                ? row.Delivery?.Location : null)));
    }

    internal static async Task<List<(TrainerId Trainer, MemberAppointment Appointment)>> TeachingAsync(
        IQueryable<TrainingSession> sessions, TrainerId? trainer, CancellationToken cancellationToken)
    {
        var rows = await (from session in sessions
                          from day in session.Occurrences
                          where day.PostponedAt == null && (trainer == null || day.ReplacementTrainerId == trainer
                              || (day.ReplacementTrainerId == null && session.TrainerId == trainer))
                          select new { session.TrainerId, day.ReplacementTrainerId, day.Schedule, session.Delivery })
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(row => (row.ReplacementTrainerId ?? row.TrainerId, At(row.Schedule, row.Delivery?.Location)));
    }

    private static MemberAppointment At(OccurrenceSchedule schedule, TrainingLocation? location) =>
        StoredValue.Read(MemberAppointment.Create(schedule, location), "Schedule");
}
