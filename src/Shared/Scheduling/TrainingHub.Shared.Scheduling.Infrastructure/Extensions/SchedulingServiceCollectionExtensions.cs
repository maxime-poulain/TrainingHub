using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.Extensions;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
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
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.Settlements;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Extensions;

/// <summary>
/// Registers the Scheduling module's infrastructure.
/// </summary>
/// <remarks>
/// Everything that persists a session, a calendar or an enrollment — the context, its unit of
/// work and the repositories — the adapters through which a session asks whether its training is
/// on offer and a notice reads whom to tell, Scheduling's own outbox, the consumers through which
/// it answers the facts of another context and writes its notices, and the two workers, which
/// settle the enrollments that have closed and stage the reminders owed. Written once for both
/// stacks, like the model it stores (ADR 0111, ADR 0118, ADR 0121, ADR 0132, ADR 0140).
/// </remarks>
public static class SchedulingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Scheduling database session, its unit of work, its repositories, the adapter of
    /// its question to the Catalog and its consumers.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the connection string is read from.</param>
    /// <returns>The same collection, so the call chains.</returns>
    public static IServiceCollection AddSchedulingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // The settlement's cadence, checked positive before the host serves anything, as the
        // outbox's is: a wrong value refuses the host rather than surfacing as the worker's first
        // failure (ADR 0033, ADR 0121).
        services.AddOptions<EnrollmentSettlementOptions>()
            .Bind(configuration.GetSection(EnrollmentSettlementOptions.SectionName))
            .Validate(
                settlement => settlement.PollInterval > TimeSpan.Zero,
                $"'{EnrollmentSettlementOptions.SectionName}:{nameof(EnrollmentSettlementOptions.PollInterval)}' must be positive.")
            .Validate(
                settlement => settlement.BatchSize > 0,
                $"'{EnrollmentSettlementOptions.SectionName}:{nameof(EnrollmentSettlementOptions.BatchSize)}' must be positive.")
            .ValidateOnStart();

        // The same promise for the attendance of the past occurrences: presuming the occurrences nobody attested
        // and completing the sessions that are settled (ADR 0145).
        services.AddOptions<AttendanceSettlementOptions>()
            .Bind(configuration.GetSection(AttendanceSettlementOptions.SectionName))
            .Validate(
                settlement => settlement.PollInterval > TimeSpan.Zero,
                $"'{AttendanceSettlementOptions.SectionName}:{nameof(AttendanceSettlementOptions.PollInterval)}' must be positive.")
            .Validate(
                settlement => settlement.BatchSize > 0,
                $"'{AttendanceSettlementOptions.SectionName}:{nameof(AttendanceSettlementOptions.BatchSize)}' must be positive.")
            .ValidateOnStart();

        // The same promise for the reminders: a cadence, a batch or a lead time that cannot work
        // stops the host at start-up (ADR 0140).
        services.AddOptions<OccurrenceReminderOptions>()
            .Bind(configuration.GetSection(OccurrenceReminderOptions.SectionName))
            .Validate(
                reminder => reminder.PollInterval > TimeSpan.Zero && reminder.LeadTime > TimeSpan.Zero,
                $"'{OccurrenceReminderOptions.SectionName}:{nameof(OccurrenceReminderOptions.PollInterval)}' and " +
                $"'{nameof(OccurrenceReminderOptions.LeadTime)}' must be positive.")
            .Validate(
                reminder => reminder.BatchSize > 0,
                $"'{OccurrenceReminderOptions.SectionName}:{nameof(OccurrenceReminderOptions.BatchSize)}' must be positive.")
            .ValidateOnStart();

        services.AddOptions<ParticipantRetentionOptions>()
            .Bind(configuration.GetSection(ParticipantRetentionOptions.SectionName))
            .Validate(settings => settings.HourUtc is >= 0 and < 24, "ParticipantRetention:HourUtc must be 0 to 23.")
            .Validate(settings => settings.BatchSize is > 0 and <= 500, "ParticipantRetention:BatchSize must be 1 to 500.")
            .Validate(settings => !settings.HeldSessionIds.Contains(Guid.Empty), "A session hold needs a valid identifier.")
            .ValidateOnStart();

        return services
            .AddScoped<ParticipantRetentionBatch>()
            .AddHostedService<ParticipantRetentionWorker>()
            .AddScoped<ISchedulingUnitOfWork, SchedulingUnitOfWork>()
            .AddScoped<ITrainingSessionRepository, TrainingSessionRepository>()
            .AddScoped<TrainerReplacementChange>()
            .AddScoped<OccurrenceCancellationChange>()
            .AddScoped<OccurrenceVenueChange>()
            .AddScoped<MakeUpChange>()
            .AddScoped<IMakeUpRepository, MakeUpRepository>()
            .AddScoped<IMakeUpQuery, MakeUpQuery>()
            // The rooms the administration closes, and what is still booked in them (ADR 0205).
            .AddScoped<RoomClosureChange>()
            .AddScoped<IRoomClosureRepository, RoomClosureRepository>()
            .AddScoped<IRoomClosureQuery, RoomClosureQuery>()
            .AddScoped<IPersonalCalendarQuery, PersonalCalendarQuery>()
            .AddScoped<IReplacementScheduleQuery, ReplacementScheduleQuery>()
            .AddScoped<ITrainerCalendarRepository, TrainerCalendarRepository>()
            .AddScoped<IEnrollmentRepository, EnrollmentRepository>()
            .AddScoped<IAttendanceSheetRepository, AttendanceSheetRepository>()
            // The survey of a completed session, its answers, and who it invites (ADR 0220).
            .AddScoped<IFeedbackSurveyRepository, FeedbackSurveyRepository>()
            .AddScoped<IFeedbackAnswerRepository, FeedbackAnswerRepository>()
            .AddScoped<IFeedbackInvitationQuery, FeedbackInvitationQuery>()
            // What happens to a comment somebody reports, and to whoever wrote it (ADR 0222).
            .AddScoped<CommentModerationChange>()
            .AddScoped<IRemovedAnswerRepository, RemovedAnswerRepository>()
            .AddScoped<IFeedbackRightRepository, FeedbackRightRepository>()
            .AddScoped<IAuthorSearchRepository, AuthorSearchRepository>()
            .AddScoped<ICommentReportQuery, CommentReportQuery>()
            .AddScoped<IFoundAuthorQuery, FoundAuthorQuery>()
            .AddScoped<IParticipantHistoryRepository, ParticipantHistoryRepository>()
            .AddScoped<IAttendanceLookupRepository, AttendanceLookupRepository>()
            // Whether a member proved their address, asked of the store no context owns (ADR 0127).
            .AddScoped<IWaitingEntryQuery, WaitingEntryQuery>()
            .AddScoped<IParticipantVerification, ParticipantVerification>()
            // Whether a session's training is on offer, asked by the session and passed on to the
            // Catalog through the port no context owns (ADR 0119).
            .AddScoped<ITrainingOffer, TrainingOffer>()
            // The places held for make-up classes nobody confirmed in time, given back by the same
            // worker just before it settles the closed enrollments (ADR 0211).
            .AddScoped<MakeUpSettlement>()
            // The seats offered to the members who waited for another session, in the ten days before
            // enrollment opens to everybody, by the same worker (ADR 0213).
            .AddScoped<WaitingPrioritySettlement>()
            // The settlement of closed enrollments: the batch a scope runs, and the worker each
            // host runs on a timer to call it (ADR 0121).
            .AddScoped<EnrollmentSettlement>()
            .AddHostedService<EnrollmentSettlementWorker>()
            // The occurrences nobody attested, presumed given, and the sessions every occurrence of which has an
            // outcome, completed: the batch a scope runs, and the worker each host runs on a timer
            // to call it (ADR 0145).
            .AddScoped<AttendanceSettlement>()
            .AddHostedService<AttendanceSettlementWorker>()
            // The reminders of the occurrences about to start: the ledger of what was settled,
            // the batch that stages what is owed, shared by both stacks, and the worker each host
            // runs on a timer to call it (ADR 0140).
            .AddScoped<IOccurrenceReminderLedger, OccurrenceReminderLedger>()
            .AddScoped<OccurrenceReminders>()
            .AddScoped<ReconfirmationInvitations>()
            .AddScoped<IReconfirmationInvitations, ReconfirmationQuery>()
            .AddScoped<IReconfirmationQuery, ReconfirmationQuery>()
            .AddScoped<IIntegrationEventHandler<EnrollmentReconfirmationDueIntegrationEvent>,
                InviteParticipantWhenEnrollmentReconfirmationDueIntegrationEventHandler>()
            // The classes postponed without a new date: their trainer is reminded, then the
            // administration is told (ADR 0197).
            .AddScoped<IPendingDateLedger, PendingDateLedger>()
            .AddScoped<IPendingDateQuery, PendingDateLedger>()
            .AddScoped<PendingDates>()
            .AddScoped<IIntegrationEventHandler<NewDateReminderDueIntegrationEvent>,
                RemindTrainerWhenNewDateReminderDueIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<NewDateEscalationDueIntegrationEvent>,
                AlertAdministrationWhenNewDateEscalationDueIntegrationEventHandler>()
            // The surveys about to close: whoever has not answered is reminded, by the same worker (ADR 0221).
            .AddScoped<IFeedbackReminderLedger, FeedbackReminderLedger>()
            .AddScoped<FeedbackReminders>()
            .AddScoped<IIntegrationEventHandler<FeedbackReminderDueIntegrationEvent>,
                RemindParticipantWhenFeedbackReminderDueIntegrationEventHandler>()
            .AddHostedService<OccurrenceReminderWorker>()
            // Scheduling's own outbox, in its own schema: the publisher its handlers ask for by
            // naming this context's unit of work stages a fact in the session that unit of work
            // saves through, and a worker of its own drains it (ADR 0002, ADR 0132).
            .AddOutbox<SchedulingDbContext, ISchedulingUnitOfWork>(configuration)
            // The six consumers that answer, in Scheduling's own sessions and calendars, what the
            // catalog did to a training and to a trainer. Registered here, beside
            // the repositories they commit through, as the catalog's are beside its own (ADR 0118).
            .AddScoped<IIntegrationEventHandler<TrainingDeletedIntegrationEvent>,
                WithdrawSessionsWhenTrainingDeletedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingTransferredIntegrationEvent>,
                WithdrawSessionsWhenTrainingTransferredIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingUnpublishedIntegrationEvent>,
                WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingWithheldIntegrationEvent>,
                WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerDeletedIntegrationEvent>,
                WithdrawSessionsWhenTrainerDeletedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerSuspendedIntegrationEvent>,
                WithdrawSessionsWhenTrainerSuspendedIntegrationEventHandler>()
            // An erased account's seats in sessions not yet begun are given back (ADR 0127).
            .AddScoped<IIntegrationEventHandler<AccountErasedIntegrationEvent>,
                WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler>()
            // What it said of trainers and trainings goes with it (ADR 0220).
            .AddScoped<IIntegrationEventHandler<AccountErasedIntegrationEvent>,
                DeleteFeedbackAnswersWhenAccountErasedIntegrationEventHandler>()
            // The notices Scheduling's own facts produce: the participants of a canceled session
            // or of a moved occurrence, the trainer of a session the system called off, and the
            // colleagues who were still to teach one of its classes (NOT-55). Who to tell
            // is read when the notice is sent, through the port below (ADR 0132).
            .AddScoped<IParticipantAccountQuery, ParticipantAccountQuery>()
            // How an enrollment's holder gets in, read when their confirmation is mailed (ADR 0138).
            .AddScoped<IEnrollmentAccessQuery, EnrollmentAccessQuery>()
            // The remote room in force, read when its participants are told it changed (ADR 0139).
            .AddScoped<IRemoteRoomQuery, RemoteRoomQuery>()
            .AddScoped<ISessionCancellationDeliveryQuery, SessionCancellationDeliveryQuery>()
            .AddScoped<IFreedColleagueQuery, FreedColleagueQuery>()
            .AddScoped<IEnrollmentRefundQuery, EnrollmentRefundQuery>()
            .AddScoped<IExclusionRefundQuery, ExclusionRefundQuery>()
            .AddScoped<IIntegrationEventHandler<TrainingSessionMaintainedIntegrationEvent>,
                NotifyParticipantsWhenTrainingSessionMaintainedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingSessionCompletedIntegrationEvent>,
                ThankParticipantsWhenTrainingSessionCompletedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>,
                NotifyParticipantsWhenTrainingSessionCanceledIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>,
                NotifyTrainerWhenTrainingSessionCanceledIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>,
                NotifyColleaguesWhenTrainingSessionCanceledIntegrationEventHandler>()
            // One class called off while the session goes on: its participants by email and by text,
            // and the trainers it concerns (ADR 0194).
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceCanceledIntegrationEvent>,
                NotifyParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceCanceledIntegrationEvent>,
                TextParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceCanceledIntegrationEvent>,
                NotifyTrainersWhenTrainingOccurrenceCanceledIntegrationEventHandler>()
            // One class held in another place: whoever was expected in the room, and its trainers
            // (ADR 0195).
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceVenueChangedIntegrationEvent>,
                NotifyParticipantsWhenTrainingOccurrenceVenueChangedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceVenueChangedIntegrationEvent>,
                NotifyTrainersWhenTrainingOccurrenceVenueChangedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrencePostponedIntegrationEvent>,
                TextParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrencePostponedIntegrationEvent>,
                NotifyParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceRescheduledIntegrationEvent>,
                TextParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceRescheduledIntegrationEvent>,
                NotifyParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler>()
            // A seat taken or given back by its member: the trainer is told, and the member is sent
            // a confirmation (ADR 0136).
            .AddScoped<IIntegrationEventHandler<ParticipantEnrolledIntegrationEvent>,
                NotifyTrainerWhenParticipantEnrolledIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantEnrolledIntegrationEvent>,
                NotifyParticipantWhenParticipantEnrolledIntegrationEventHandler>()
            // The warning has its own delivery ledger entry, independent of both ordinary notices.
            .AddScoped<INegativeRecordQuery, NegativeRecordQuery>()
            .AddScoped<IIntegrationEventHandler<ParticipantEnrolledIntegrationEvent>,
                AlertTrainerWhenParticipantEnrolledIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerReplacementChangedIntegrationEvent>,
                NotifyPeopleWhenTrainerReplacementChangedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<AnswerRemovedIntegrationEvent>,
                WarnAuthorWhenAnswerRemovedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<EnrollmentRefusedIntegrationEvent>,
                NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<SeatOfferedIntegrationEvent>,
                InviteMemberWhenSeatOfferedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantDeclinedOccurrenceIntegrationEvent>,
                NotifyTrainerWhenParticipantDeclinedOccurrenceIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantDeclinedOccurrenceIntegrationEvent>,
                NotifyParticipantWhenParticipantDeclinedOccurrenceIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipationBreakRequestedIntegrationEvent>,
                NotifyTrainerWhenParticipationBreakRequestedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipationBreakDecidedIntegrationEvent>,
                NotifyParticipantWhenParticipationBreakDecidedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantReturnedFromBreakIntegrationEvent>,
                NotifyTrainerWhenParticipantReturnedFromBreakIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<MakeUpChangedIntegrationEvent>,
                NotifyParticipantWhenMakeUpChangedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<MakeUpChangedIntegrationEvent>,
                NotifyTrainerWhenMakeUpChangedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<RoomClosureAffectedSessionIntegrationEvent>,
                NotifyTrainerWhenRoomClosureAffectedSessionIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantLeftIntegrationEvent>,
                NotifyTrainerWhenParticipantLeftIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantWithdrewIntegrationEvent>,
                NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantWithdrewIntegrationEvent>,
                NotifyParticipantWhenParticipantWithdrewIntegrationEventHandler>()
            // A seat changed for one occurrence: the trainer is told, and the participant is sent a
            // confirmation (ADR 0143).
            .AddScoped<IIntegrationEventHandler<ParticipantChangedSeatIntegrationEvent>,
                NotifyTrainerWhenParticipantChangedSeatIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<ParticipantChangedSeatIntegrationEvent>,
                NotifyParticipantWhenParticipantChangedSeatIntegrationEventHandler>()
            // What a reminder says of an occurrence, read when it is written, and the consumer
            // that writes it (ADR 0140).
            .AddScoped<IOccurrenceReminderQuery, OccurrenceReminderQuery>()
            .AddScoped<IIntegrationEventHandler<TrainingOccurrenceReminderDueIntegrationEvent>,
                RemindParticipantWhenTrainingOccurrenceReminderDueIntegrationEventHandler>()
            // A changed remote room, told to whoever joins it (ADR 0139).
            .AddScoped<IIntegrationEventHandler<TrainingSessionRemoteAccessChangedIntegrationEvent>,
                NotifyRemoteParticipantsWhenTrainingSessionRemoteAccessChangedIntegrationEventHandler>()
            // Registered through the registry of migrated contexts, so the start-up step and the
            // readiness probes hear of this context without naming it (ADR 0109).
            .AddMigratedDbContext<SchedulingDbContext>((serviceProvider, options) =>
            {
                // The database every context shares, under the one key they all read: a second
                // database would turn a transaction spanning two contexts into a distributed one,
                // which this platform cannot coordinate (ADR 0040). What is this context's own is
                // the schema, and the history of its migrations is kept there with its tables, so
                // it never shares a ledger with another context's (ADR 0114).
                options.UseSqlServer(
                        configuration.GetConnectionString("TrainingContext"),
                        sqlServer => sqlServer.MigrationsHistoryTable(
                            HistoryRepository.DefaultTableName,
                            SchedulingDbContext.Schema))
                    .AddInterceptors(
                        serviceProvider.GetRequiredService<DomainEventInterceptor>(),
                        serviceProvider.GetRequiredService<AuditableEntitiesInterceptor>());

                // Parameter values only ever reach the logs in Development; production logs stay
                // free of what a trainer wrote.
                if (serviceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
                {
                    options.EnableSensitiveDataLogging();
                }
            });
    }
}
