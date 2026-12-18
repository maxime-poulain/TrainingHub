using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

/// <summary>
/// The EF Core session over the Scheduling context's tables.
/// </summary>
/// <remarks>
/// One context per bounded context, in the database every context shares: this one maps the
/// Scheduling aggregates and nothing else, into the <c>scheduling</c> schema, and keeps the
/// history of its migrations in that schema too. What belongs to Scheduling can then be read off
/// the database itself, and its schema evolves without a migration of another context ever naming
/// one of its tables (ADR 0114). Its outbox lives there as well: a fact Scheduling publishes is
/// staged by the very save that commits the change behind it (ADR 0002, ADR 0132).
/// </remarks>
public sealed class SchedulingDbContext(DbContextOptions<SchedulingDbContext> options) : DbContext(options)
{
    /// <summary>
    /// The SQL schema every table of this context lives in, its migrations history included.
    /// </summary>
    public const string Schema = "scheduling";

    /// <summary>
    /// The training sessions table.
    /// </summary>
    public DbSet<TrainingSession> TrainingSessions { get; set; } = null!;

    /// <summary>
    /// The trainer calendars table.
    /// </summary>
    public DbSet<TrainerCalendar> TrainerCalendars { get; set; } = null!;

    /// <summary>
    /// The enrollments table.
    /// </summary>
    public DbSet<Enrollment> Enrollments { get; set; } = null!;

    /// <summary>
    /// The attendance sheets table: one per occurrence (ADR 0145).
    /// </summary>
    public DbSet<AttendanceSheet> AttendanceSheets { get; set; } = null!;

    /// <summary>
    /// The reminder ledger: one line per enrollment, occurrence and start settled (ADR 0140).
    /// </summary>
    public DbSet<OccurrenceReminder> OccurrenceReminders { get; set; } = null!;

    /// <summary>
    /// Places the model in its schema, applies every configuration this assembly declares, and
    /// maps the context's own outbox.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SchedulingDbContext).Assembly);
        modelBuilder.ApplyOutbox();
    }
}
