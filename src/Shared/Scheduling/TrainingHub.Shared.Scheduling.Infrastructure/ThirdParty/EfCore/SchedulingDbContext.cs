using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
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
    /// The feedback surveys table: one per completed session (ADR 0220).
    /// </summary>
    public DbSet<FeedbackSurvey> FeedbackSurveys { get; set; } = null!;

    /// <summary>
    /// The answers to feedback surveys: one per enrollment that answered (ADR 0220).
    /// </summary>
    public DbSet<FeedbackAnswer> FeedbackAnswers { get; set; } = null!;

    /// <summary>
    /// The answers the administration removed (ADR 0222).
    /// </summary>
    public DbSet<RemovedAnswer> RemovedAnswers { get; set; } = null!;

    /// <summary>
    /// What still counts against each warned member who answers surveys: one row per member (ADR 0225).
    /// </summary>
    public DbSet<FeedbackRight> FeedbackRights { get; set; } = null!;

    /// <summary>
    /// Who searched for the author of a removed comment, and why (ADR 0222).
    /// </summary>
    public DbSet<AuthorSearch> AuthorSearches { get; set; } = null!;

    /// <summary>
    /// The classes participants make up in another session (ADR 0200).
    /// </summary>
    public DbSet<MakeUp> MakeUps { get; set; } = null!;

    /// <summary>
    /// The periods during which rooms cannot be booked (ADR 0205).
    /// </summary>
    public DbSet<RoomClosure> RoomClosures { get; set; } = null!;

    /// <summary>
    /// The reminder ledger: one line per enrollment, occurrence and start settled (ADR 0140).
    /// </summary>
    public DbSet<OccurrenceReminder> OccurrenceReminders { get; set; } = null!;

    /// <summary>
    /// The follow-up ledger: who was asked for a new date, once per postponement (ADR 0197).
    /// </summary>
    public DbSet<PendingDateFollowUp> PendingDateFollowUps { get; set; } = null!;

    /// <summary>
    /// The survey reminder ledger: one line per survey whose participants were reminded (ADR 0221).
    /// </summary>
    public DbSet<FeedbackReminder> FeedbackReminders { get; set; } = null!;

    /// <summary>
    /// Places the model in its schema, applies every configuration this assembly declares, and
    /// maps the context's own outbox.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SchedulingDbContext).Assembly);
        modelBuilder.ApplyOutbox();

        // Index the normalized code in the delivery document without duplicating its ownership.
        // Old documents and remote sessions have no such path and return null.
        var sessions = modelBuilder.Entity<TrainingSession>();
        sessions.Property<string>("RoomCode")
            .HasMaxLength(40)
            .HasComputedColumnSql(Database.IsSqlServer()
                ? "CASE WHEN ISJSON([Delivery]) = 1 THEN CONVERT(nvarchar(40), JSON_VALUE([Delivery], '$.Location.RoomCode')) END"
                : "CASE WHEN json_valid(Delivery) THEN json_extract(Delivery, '$.Location.RoomCode') END");
        sessions.HasIndex("RoomCode", nameof(TrainingSession.Status));

        // The room of an occurrence held elsewhere: null while it is held in its session's own room,
        // and empty when the place it moved to is no managed room (ADR 0195).
        modelBuilder.Entity<TrainingOccurrence>().Property<string>("RoomCode")
            .HasMaxLength(40)
            .HasComputedColumnSql(Database.IsSqlServer()
                ? "CASE WHEN ISJSON([VenueChanges]) = 1 AND [VenueChanges] <> N'[]' THEN COALESCE(CONVERT(nvarchar(40), JSON_VALUE([VenueChanges], '$[0].NewVenue.Location.RoomCode')), N'') END"
                : "CASE WHEN json_valid(VenueChanges) AND json_array_length(VenueChanges) > 0 THEN COALESCE(json_extract(VenueChanges, '$[0].NewVenue.Location.RoomCode'), '') END");
    }
}
