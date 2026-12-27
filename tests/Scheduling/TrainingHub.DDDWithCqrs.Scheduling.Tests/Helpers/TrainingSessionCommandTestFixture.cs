using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingEntry;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingPriority;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.JoinWaitingList;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.LeaveWaitingList;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetWaitingEntry;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetWaitingPriority;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackSurveys.GetPage;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackRights.GetByCurrentMember;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackSurveys.GetByTrainingSessionId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetPage;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackRights.GetByCurrentMember;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetByTrainingSessionId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Delete;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.GetByEnrollmentId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Give;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackAnswers.GetByEnrollmentId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetByCurrentTrainer;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetClasses;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.MakeUps.GetByCurrentTrainer;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.MakeUps.GetClasses;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Confirm;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Propose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Refuse;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Reviews;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.History;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ExcludeEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordReprimand;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RefuseEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ReinstateEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.AddOccurrences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetOccurrencePreview;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetOccurrencePreview;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.CreateUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.ChangeUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.RemoveUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.GetByCurrentTrainer;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainerCalendars.GetByCurrentTrainer;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;
using TrainingHub.Shared.CQS;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTaughtMinutes;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareTaughtMinutes;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareNotGiven;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.EvaluateParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetByOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetSessionEvaluations;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordTime;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTime;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordObservation;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Absences;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.GetByOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.GetSessionEvaluations;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Common.Results;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetByCurrentParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetPrerequisites;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Absences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ChangeSeat;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeclineOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Leave;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Reconfirm;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RetractParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ReturnFromParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.DecideParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.OfferedSessions.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainerId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeOccurrenceSchedule;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangePrice;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Discard;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RemoveOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RescheduleOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.InviteAfterClose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Unpublish;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetByCurrentParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetPrerequisites;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.OfferedSessions.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Reviews.GetByTrainerId;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Reviews.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetParticipants;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;

/// <summary>
/// Everything a command of the Scheduling context runs against.
/// </summary>
/// <remarks>
/// The repositories and the unit of work are the production ones over a database that lives for
/// one test. What stands in is only what belongs to somebody else: the Catalog's answers to which
/// trainer owns a training and whether it is on offer, the caller, and the clock.
/// </remarks>
public sealed class TrainingSessionCommandTestFixture : IAsyncDisposable
{
    private readonly SchedulingStore _store;
    private readonly Dictionary<Guid, TrainerId> _trainingOwners = [];
    private readonly Dictionary<Guid, SuggestedTrainingPrice> _suggestedPrices = [];
    private readonly RosterAccounts _accounts = new();
    private readonly Dictionary<Guid, string> _trainingTitles = [];
    private readonly Dictionary<Guid, string> _prerequisites = [];
    private readonly HashSet<Guid> _trainingsOffTheOffer = [];
    private readonly HashSet<Guid> _withheldTrainings = [];
    private readonly HashSet<Guid> _trainersWithoutAPage = [];

    private TrainingSessionCommandTestFixture(SchedulingStore store) => _store = store;

    /// <summary>Whether the Catalog answers that a training is on offer; every training is, until a test says otherwise.</summary>
    public bool TrainingsAreOnOffer { get; set; } = true;

    /// <summary>The trainer the use cases run as, until a test says otherwise.</summary>
    public TrainerId Caller { get; private set; } = TrainerId.Generate();

    /// <summary>
    /// The account behind <see cref="Caller"/>: the one that acts, as when it cancels a session,
    /// and never the one that names the trainer.
    /// </summary>
    public UserId CallerAccount { get; private set; } = UserId.Create(Guid.NewGuid());

    /// <summary>The account authorized to correct an exclusion.</summary>
    public UserId Administrator { get; } = UserId.Generate();

    /// <summary>Exercise the administrative command path.</summary>
    public bool ActingForCenter { get; set; }

    /// <summary>The member the enrollment messages run as, until a test says otherwise.</summary>
    public UserId Member { get; private set; } = UserId.Create(Guid.NewGuid());

    /// <summary>The trainer the member also is, or <see langword="null"/> while they offer no training.</summary>
    public TrainerId? MemberAsTrainer { get; set; }

    /// <summary>
    /// The present instant of the handlers wired to it, <see cref="Moments.Now"/> until a test moves it.
    /// </summary>
    public DateTimeOffset Now { get; set; } = Moments.Now;

    /// <summary>Whether the accounts answer that the member proved their address; they did, until a test says otherwise.</summary>
    public bool MemberIsVerified { get; set; } = true;

    /// <summary>Builds the database the fixture runs against.</summary>
    /// <returns>The fixture.</returns>
    public static async Task<TrainingSessionCommandTestFixture> CreateAsync()
        => new(await SchedulingStore.CreateAsync());

    /// <summary>Declares a training of the Catalog, owned by an account.</summary>
    /// <param name="owner">The trainer who owns it.</param>
    /// <returns>The identifier of the training.</returns>
    public Guid ATrainingOwnedBy(TrainerId owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        var trainingId = Guid.NewGuid();
        _trainingOwners.Add(trainingId, owner);

        return trainingId;
    }

    /// <summary>Makes the Catalog answer that a training suggests a price (ADR 0125).</summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="amountExcludingVat">The suggested amount excluding VAT.</param>
    /// <param name="vatRate">The VAT rate, in percent.</param>
    public void SuggestsAPrice(Guid trainingId, decimal amountExcludingVat, int vatRate)
        => _suggestedPrices[trainingId] = new SuggestedTrainingPrice(amountExcludingVat, vatRate);

    /// <summary>Makes the following use cases run as another trainer.</summary>
    /// <returns>That trainer.</returns>
    public TrainerId SignInAsAnotherTrainer() => Caller = TrainerId.Generate();

    /// <summary>The participant now signs in to teach under the same account.</summary>
    public void SignInAsTheParticipatingTrainer()
    {
        CallerAccount = Member;
        MemberAsTrainer = SignInAsAnotherTrainer();
    }

    /// <summary>Makes the following enrollment messages run as another member, a verified one.</summary>
    /// <returns>That member.</returns>
    public UserId SignInAsAnotherMember()
    {
        MemberAsTrainer = null;
        MemberIsVerified = true;
        return Member = UserId.Create(Guid.NewGuid());
    }

    /// <summary>Makes the Catalog answer what a training is called.</summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="title">Its title.</param>
    public void NameTraining(Guid trainingId, string title) => _trainingTitles[trainingId] = title;

    /// <summary>Makes the Catalog answer what a training asks its participants to know (ADR 0203).</summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="prerequisites">Its prerequisites, as its trainer wrote them.</param>
    public void StatePrerequisites(Guid trainingId, string prerequisites) => _prerequisites[trainingId] = prerequisites;

    /// <summary>
    /// Takes a training off the catalog's offer, as its trainer withdrawing it does: the Catalog
    /// still holds it and still states its title.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    public void TakeTrainingOffTheOffer(Guid trainingId) => _trainingsOffTheOffer.Add(trainingId);

    /// <summary>
    /// Makes the Catalog answer that the administration withholds a training: off the offer, still
    /// held and still titled, and said to be withheld.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    public void WithholdTraining(Guid trainingId)
    {
        _trainingsOffTheOffer.Add(trainingId);
        _withheldTrainings.Add(trainingId);
    }

    /// <summary>
    /// Makes the Catalog answer that the administration released a training: no longer withheld,
    /// and still off the offer until its owner publishes it again.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    public void ReleaseTraining(Guid trainingId) => _withheldTrainings.Remove(trainingId);

    /// <summary>
    /// Makes the Catalog answer that a trainer has no public page, as it does once nothing of theirs
    /// is on offer. Every trainer has one until a test says otherwise.
    /// </summary>
    /// <param name="trainerId">The trainer.</param>
    public void TakeDownThePageOf(TrainerId trainerId)
    {
        ArgumentNullException.ThrowIfNull(trainerId);

        _trainersWithoutAPage.Add(trainerId.Value);
    }

    /// <summary>Makes the Catalog forget a training, as its deletion does.</summary>
    /// <param name="trainingId">The training.</param>
    public void DeleteTraining(Guid trainingId)
    {
        _trainingTitles.Remove(trainingId);
        _prerequisites.Remove(trainingId);
    }

    /// <summary>Gives an account a name, as registration does.</summary>
    /// <param name="account">The account.</param>
    /// <param name="firstname">Its holder's first name.</param>
    /// <param name="lastname">Its holder's last name.</param>
    public void NameAccount(UserId account, string firstname, string lastname)
    {
        ArgumentNullException.ThrowIfNull(account);

        _accounts.Register(account.Value, firstname, lastname);
    }

    /// <summary>Remove the Identity account without changing anything in Scheduling.</summary>
    public void EraseMemberAccount() => _accounts.Erase(Member.Value);

    /// <summary>Queries the caller's private calendar in a separate request.</summary>
    public async Task<TrainerCalendarDto> GetCalendarAsync()
    {
        await using var context = _store.OpenSession();
        return await new GetTrainerCalendarByCurrentTrainerQueryHandler(
                context, new SignedInUser(Caller, CallerAccount), new FixedClock(Now))
            .Handle(new GetTrainerCalendarByCurrentTrainerQuery(), CancellationToken.None);
    }

    /// <summary>Handles one command in a scope of its own, as a request would.</summary>
    /// <param name="command">The command.</param>
    /// <param name="saveFails">The exception the save throws, to play a lost race.</param>
    /// <param name="overtakenBy">What commits just before the first save, which then loses the race.</param>
    /// <returns>What the handler answered.</returns>
    public async Task<Result> SendAsync(
        ICommand<Result> command, Exception? saveFails = null, Func<Task>? overtakenBy = null)
    {
        ArgumentNullException.ThrowIfNull(command);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = (saveFails, overtakenBy) switch
        {
            ({ } failure, _) => new FailingUnitOfWork(failure),
            (_, { } rival) => PublishedSessions.Overtaken(context, rival),
            _ => new SchedulingUnitOfWork(context),
        };
        var sessions = new TrainingSessionRepository(context);
        ICurrentUserService caller = ActingForCenter
            ? new SignedInMember(Administrator, null, true)
            : new SignedInUser(Caller, CallerAccount);
        var member = new SignedInMember(Member, MemberAsTrainer);

        return command switch
        {
            CreateUnavailabilityCommand createBlock => await new CreateUnavailabilityCommandHandler(
                new TrainerCalendarRepository(context), caller, unitOfWork, new FixedClock(Now))
                .Handle(createBlock, CancellationToken.None),
            ChangeUnavailabilityCommand changeBlock => await new ChangeUnavailabilityCommandHandler(
                new TrainerCalendarRepository(context), caller, unitOfWork, new FixedClock(Now))
                .Handle(changeBlock, CancellationToken.None),
            RemoveUnavailabilityCommand removeBlock => await new RemoveUnavailabilityCommandHandler(
                new TrainerCalendarRepository(context), caller, unitOfWork, new FixedClock(Now))
                .Handle(removeBlock, CancellationToken.None),
            CreateTrainingSessionCommand create => await new CreateTrainingSessionCommandHandler(
                sessions, new TrainingOwners(_trainingOwners), new IndicativePrices(_suggestedPrices), caller, unitOfWork)
                .Handle(create, CancellationToken.None),
            AddTrainingOccurrencesCommand batch => await new AddTrainingOccurrencesCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(batch, CancellationToken.None),
            PlanTrainingOccurrenceCommand plan => await new PlanTrainingOccurrenceCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(plan, CancellationToken.None),
            ChangeTrainingSessionDeliveryCommand delivery => await new ChangeTrainingSessionDeliveryCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(delivery, CancellationToken.None),
            ChangeTrainingSessionEnrollmentPeriodCommand enrollment => await new ChangeTrainingSessionEnrollmentPeriodCommandHandler(
                sessions, caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(enrollment, CancellationToken.None),
            ChangeTrainingSessionMinimumParticipantsCommand minimum => await new ChangeTrainingSessionMinimumParticipantsCommandHandler(
                sessions, caller, unitOfWork)
                .Handle(minimum, CancellationToken.None),
            ChangeTrainingSessionPriceCommand price => await new ChangeTrainingSessionPriceCommandHandler(
                sessions, caller, unitOfWork)
                .Handle(price, CancellationToken.None),
            PublishTrainingSessionCommand publish => await new PublishTrainingSessionCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new CatalogOffer(TrainingsAreOnOffer), new FixedClock(Moments.Now), unitOfWork)
                .Handle(publish, CancellationToken.None),
            CancelTrainingSessionCommand cancel => await new CancelTrainingSessionCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(cancel, CancellationToken.None),
            DiscardTrainingSessionCommand discard => await new DiscardTrainingSessionCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, unitOfWork)
                .Handle(discard, CancellationToken.None),
            ChangeTrainingOccurrenceScheduleCommand move => await new ChangeTrainingOccurrenceScheduleCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(move, CancellationToken.None),
            RemoveTrainingOccurrenceCommand remove => await new RemoveTrainingOccurrenceCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(remove, CancellationToken.None),
            RescheduleTrainingOccurrenceCommand reschedule => await new RescheduleTrainingOccurrenceCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(reschedule, CancellationToken.None),
            InviteAfterCloseCommand invite => await new InviteAfterCloseCommandHandler(
                sessions, caller, new FixedClock(Now), unitOfWork)
                .Handle(invite, CancellationToken.None),
            UnpublishTrainingSessionCommand unpublish => await new UnpublishTrainingSessionCommandHandler(
                sessions, caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(unpublish, CancellationToken.None),
            ExcludeEnrollmentCommand exclude => await new ExcludeEnrollmentCommandHandler(
                sessions, new EnrollmentRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(exclude, CancellationToken.None),
            RefuseEnrollmentCommand refusal => await new RefuseEnrollmentCommandHandler(
                sessions, new EnrollmentRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(refusal, CancellationToken.None),
            RecordReprimandCommand reprimand => await new RecordReprimandCommandHandler(
                sessions, new EnrollmentRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(reprimand, CancellationToken.None),
            ReinstateEnrollmentCommand reinstate => await new ReinstateEnrollmentCommandHandler(
                sessions, new EnrollmentRepository(context), new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(reinstate, CancellationToken.None),
            EnrollInTrainingSessionCommand enroll => await new EnrollInTrainingSessionCommandHandler(
                sessions, new EnrollmentRepository(context), new MakeUpRepository(context), new Verification(MemberIsVerified),
                new TrainingTitles(_trainingTitles), new TrainingPrerequisites(_prerequisites), member, new FixedClock(Now), unitOfWork)
                .Handle(enroll, CancellationToken.None),
            RequestAttendanceReviewCommand challenge => await new RequestAttendanceReviewCommandHandler(
                new EnrollmentRepository(context), new AttendanceSheetRepository(context), unitOfWork, member, new FixedClock(Now))
                .Handle(challenge, CancellationToken.None),
            DecideAttendanceReviewCommand decision => await new DecideAttendanceReviewCommandHandler(
                new AttendanceSheetRepository(context), unitOfWork, caller, new FixedClock(Now))
                .Handle(decision, CancellationToken.None),
            ReportAbsenceCommand report => await new ReportAbsenceCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(report, CancellationToken.None),
            RetractAbsenceCommand retract => await new RetractAbsenceCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(retract, CancellationToken.None),
            ReviewAbsenceCommand review => await new ReviewAbsenceCommandHandler(
                sessions, new EnrollmentRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(review, CancellationToken.None),
            ChangeEnrollmentSeatCommand changeSeat => await new ChangeEnrollmentSeatCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(changeSeat, CancellationToken.None),
            OpenAttendanceSheetCommand open => await new OpenAttendanceSheetCommandHandler(
                sessions, new EnrollmentRepository(context), new AttendanceSheetRepository(context), new MakeUpRepository(context), caller,
                new FixedClock(Now), unitOfWork)
                .Handle(open, CancellationToken.None),
            EvaluateParticipantCommand evaluation => await new EvaluateParticipantCommandHandler(
                sessions, new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(evaluation, CancellationToken.None),
            RecordAttendanceTimeCommand time => await new RecordAttendanceTimeCommandHandler(
                sessions, new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(time, CancellationToken.None),
            CorrectAttendanceTimeCommand revision => await new CorrectAttendanceTimeCommandHandler(
                new AttendanceSheetRepository(context), unitOfWork, new SignedInMember(UserId.Generate(), null), new FixedClock(Now))
                .Handle(revision, CancellationToken.None),
            RecordAttendanceObservationCommand observation => await new RecordAttendanceObservationCommandHandler(
                sessions, new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(observation, CancellationToken.None),
            CorrectTaughtMinutesCommand corrected => await new CorrectTaughtMinutesCommandHandler(
                new AttendanceSheetRepository(context), unitOfWork, new SignedInMember(UserId.Generate(), null), new FixedClock(Now))
                .Handle(corrected, CancellationToken.None),
            DeclareTaughtMinutesCommand declared => await new DeclareTaughtMinutesCommandHandler(
                sessions, new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(declared, CancellationToken.None),
            CorrectAttendanceMarkCommand correction => await new CorrectAttendanceMarkCommandHandler(
                new AttendanceSheetRepository(context), unitOfWork, new SignedInMember(UserId.Generate(), null), new FixedClock(Now))
                .Handle(correction, CancellationToken.None),
            RecordAttendanceMarkCommand mark => await new RecordAttendanceMarkCommandHandler(
                sessions, new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(mark, CancellationToken.None),
            CloseAttendanceSheetCommand close => await new CloseAttendanceSheetCommandHandler(
                sessions, new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(close, CancellationToken.None),
            DeclareOccurrenceNotGivenCommand notGiven => await new DeclareOccurrenceNotGivenCommandHandler(
                sessions, new AttendanceSheetRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(notGiven, CancellationToken.None),
            GiveFeedbackCommand feedback => await new GiveFeedbackCommandHandler(
                new FeedbackSurveyRepository(context), new FeedbackAnswerRepository(context), new RemovedAnswerRepository(context),
                new FeedbackRightRepository(context), new EnrollmentRepository(context), new AttendanceSheetRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(feedback, CancellationToken.None),
            DeleteFeedbackCommand deletion => await new DeleteFeedbackCommandHandler(
                new FeedbackAnswerRepository(context), member, unitOfWork)
                .Handle(deletion, CancellationToken.None),
            ReconfirmEnrollmentCommand reconfirm => await new ReconfirmEnrollmentCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(reconfirm, CancellationToken.None),
            LeaveEnrollmentCommand leave => await new LeaveEnrollmentCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(leave, CancellationToken.None),
            DeclineOccurrenceCommand decline => await new DeclineOccurrenceCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(decline, CancellationToken.None),
            RequestParticipationBreakCommand request => await new RequestParticipationBreakCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(request, CancellationToken.None),
            RetractParticipationBreakCommand takeBack => await new RetractParticipationBreakCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(takeBack, CancellationToken.None),
            ReturnFromParticipationBreakCommand comeback => await new ReturnFromParticipationBreakCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(comeback, CancellationToken.None),
            DecideParticipationBreakCommand answer => await new DecideParticipationBreakCommandHandler(
                sessions, new EnrollmentRepository(context), caller, new FixedClock(Now), unitOfWork)
                .Handle(answer, CancellationToken.None),
            RequestMakeUpCommand ask => await new RequestMakeUpCommandHandler(MakeUps(member)).Handle(ask, CancellationToken.None),
            ProposeMakeUpCommand propose => await new ProposeMakeUpCommandHandler(MakeUps(caller)).Handle(propose, CancellationToken.None),
            RefuseMakeUpCommand refuse => await new RefuseMakeUpCommandHandler(MakeUps(caller)).Handle(refuse, CancellationToken.None),
            ConfirmMakeUpCommand confirm => await new ConfirmMakeUpCommandHandler(MakeUps(member)).Handle(confirm, CancellationToken.None),
            CancelMakeUpCommand giveUp => await new CancelMakeUpCommandHandler(MakeUps(member)).Handle(giveUp, CancellationToken.None),
            JoinWaitingListCommand join => await new JoinWaitingListCommandHandler(
                sessions, new EnrollmentRepository(context), new Verification(MemberIsVerified), member, new FixedClock(Now), unitOfWork)
                .Handle(join, CancellationToken.None),
            LeaveWaitingListCommand stop => await new LeaveWaitingListCommandHandler(
                sessions, new EnrollmentRepository(context), new Verification(MemberIsVerified), member, new FixedClock(Now), unitOfWork)
                .Handle(stop, CancellationToken.None),
            WithdrawEnrollmentCommand withdraw => await new WithdrawEnrollmentCommandHandler(
                sessions, new EnrollmentRepository(context), member, new FixedClock(Now), unitOfWork)
                .Handle(withdraw, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.GetType().Name, "No handler is wired for that command.")
        };

        MakeUpChange MakeUps(ICurrentUserService actor) => new(new MakeUpRepository(context), new EnrollmentRepository(context),
            sessions, new AttendanceSheetRepository(context), actor, unitOfWork, new FixedClock(Now));
    }

    /// <summary>Reads what the member confirms before taking a seat, as its query handler does.</summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <returns>What to confirm, or <see langword="null"/> when no such session is published.</returns>
    public async Task<SessionPrerequisitesDto?> GetPrerequisitesAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();

        return await new GetPrerequisitesByTrainingSessionIdQueryHandler(context, new TrainingPrerequisites(_prerequisites))
            .Handle(new GetPrerequisitesByTrainingSessionIdQuery { TrainingSessionId = trainingSessionId }, CancellationToken.None);
    }

    /// <summary>Reads the survey of one of the trainer's sessions, as its query handler does.</summary>
    public async Task<SessionFeedbackDto?> GetFeedbackAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();
        return await new GetFeedbackByTrainingSessionIdQueryHandler(
                context, new SignedInUser(Caller, CallerAccount))
            .Handle(new GetFeedbackByTrainingSessionIdQuery(trainingSessionId), CancellationToken.None);
    }

    /// <summary>Reads the answer the member gave, as its query handler does.</summary>
    public async Task<FeedbackAnswerDto?> GetFeedbackAnswerAsync(Guid enrollmentId)
    {
        await using var context = _store.OpenSession();
        return await new GetFeedbackAnswerByEnrollmentIdQueryHandler(
                context, new SignedInMember(Member, MemberAsTrainer), new FixedClock(Now))
            .Handle(new GetFeedbackAnswerByEnrollmentIdQuery(enrollmentId), CancellationToken.None);
    }

    /// <summary>Reads the member's own right to answer surveys.</summary>
    public async Task<FeedbackRightDto> GetFeedbackRightAsync()
    {
        await using var context = _store.OpenSession();
        return await new GetFeedbackRightByCurrentMemberQueryHandler(
                context, new SignedInMember(Member, MemberAsTrainer), new FixedClock(Now))
            .Handle(new GetFeedbackRightByCurrentMemberQuery(), CancellationToken.None);
    }

    /// <summary>Reads one page of the surveyed sessions, as the administration does.</summary>
    public async Task<PagedResult<SurveyedSessionDto>> GetSurveyedSessionsAsync(PageRequest paging)
    {
        await using var context = _store.OpenSession();
        return await new GetSurveyedSessionsQueryHandler(context, new TrainingTitles(_trainingTitles))
            .Handle(new GetSurveyedSessionsQuery(paging), CancellationToken.None);
    }

    /// <summary>Reads the public reviews of a training, as anybody would (ADR 0223).</summary>
    public async Task<PublicReviewsDto?> GetTrainingReviewsAsync(Guid trainingId, PageRequest paging)
    {
        await using var context = _store.OpenSession();
        return await new GetReviewsByTrainingIdQueryHandler(
                context, new TrainingOffers(_trainingTitles, _trainingsOffTheOffer, _withheldTrainings))
            .Handle(new GetReviewsByTrainingIdQuery { TrainingId = trainingId, Paging = paging }, CancellationToken.None);
    }

    /// <summary>Reads the public reviews of a trainer, as anybody would (ADR 0223).</summary>
    public async Task<PublicReviewsDto?> GetTrainerReviewsAsync(Guid trainerId, PageRequest paging)
    {
        await using var context = _store.OpenSession();
        return await new GetReviewsByTrainerIdQueryHandler(context, new TrainerPages(_trainersWithoutAPage))
            .Handle(new GetReviewsByTrainerIdQuery { TrainerId = trainerId, Paging = paging }, CancellationToken.None);
    }

    /// <summary>Stores a participant's answer, 5 stars for the trainer and 3 for the training, with these comments.</summary>
    public Task<FeedbackAnswer> AnAnswerAsync(
        SurveyedSession surveyed, Enrollment enrollment, string? onTheTrainer = null, string? onTheTraining = null)
        => PublishedSessions.AnswerAsync(_store, surveyed, enrollment, Now, onTheTrainer, trainingComment: onTheTraining);

    /// <summary>A completed session of <see cref="Caller"/> with its survey open, and one participant who missed the class.</summary>
    public Task<SurveyedSession> ASurveyedSessionAsync(int present, DateTimeOffset completedAt, UserId? first = null)
        => PublishedSessions.SurveyedAsync(_store, Caller, present, completedAt, first);

    /// <summary>Has an administrator remove the answer of a participant for its comment on the trainer.</summary>
    public Task RemoveAnswerAsync(Enrollment enrollment) => PublishedSessions.RemoveAnswerAsync(_store, enrollment, Now);

    /// <summary>Stores the warnings of a member, one for each instant an answer of theirs was removed.</summary>
    public Task WarnAsync(UserId member, params DateTimeOffset[] removals) => PublishedSessions.WarnAsync(_store, member, removals);

    /// <summary>A completed session followed by two participants on break for one class, only one of whom attended another.</summary>
    public Task<SurveyedSession> ASurveyedSessionAfterABreakAsync(DateTimeOffset completedAt)
        => PublishedSessions.SurveyedAfterABreakAsync(_store, completedAt);

    /// <summary>Makes the following member use cases run as this member again.</summary>
    /// <param name="member">The member.</param>
    public void SignInAs(UserId member) => Member = member;

    /// <summary>Makes the following member use cases run as one of the participants.</summary>
    public void SignInAs(Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        Member = enrollment.Participant;
    }

    /// <summary>Reads the answers about a session back through a session of its own, whoever gave them.</summary>
    public async Task<IReadOnlyList<FeedbackAnswer>> ReadAnswersAsync(TrainingSessionId trainingSessionId)
    {
        await using var context = _store.OpenSession();
        return await new FeedbackAnswerRepository(context).GetBySessionsAsync([trainingSessionId]);
    }

    /// <summary>Reads one of the member's enrollments, as its query handler does.</summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <returns>The enrollment, or <see langword="null"/> when the member has no such enrollment.</returns>
    public async Task<EnrollmentDto?> GetEnrollmentAsync(Guid enrollmentId)
    {
        await using var context = _store.OpenSession();

        return await new GetEnrollmentByIdQueryHandler(
                context, _accounts, new SignedInMember(Member, MemberAsTrainer), new TrainingTitles(_trainingTitles),
                new TrainingOffers(_trainingTitles, _trainingsOffTheOffer, _withheldTrainings),
                new TrainerPages(_trainersWithoutAPage),
                new ExclusionRefundQuery(context), new EnrollmentRefundQuery(context),
                new FeedbackInvitationQuery(context), MakeUpsOf(context), new FixedClock(Now))
            .Handle(new GetEnrollmentByIdQuery(enrollmentId), CancellationToken.None);
    }

    /// <summary>Read the selected member's current sessions through the administrative query.</summary>
    public async Task<PagedResult<DisciplineCaseDto>> GetDisciplineCasesAsync()
    {
        await using var context = _store.OpenSession();
        return await new GetDisciplineCasesByParticipantIdQueryHandler(
                context, new TrainingTitles(_trainingTitles), new ExclusionRefundQuery(context), new FixedClock(Now), _accounts)
            .Handle(new GetDisciplineCasesByParticipantIdQuery { ParticipantId = Member.Value }, CancellationToken.None);
    }

    /// <summary>Reads the first page of the member's enrollments, as its query handler does.</summary>
    /// <returns>The page.</returns>
    public async Task<PagedResult<EnrollmentDto>> GetMemberEnrollmentsAsync()
    {
        await using var context = _store.OpenSession();

        return await new GetEnrollmentsByCurrentParticipantQueryHandler(
                context, new SignedInMember(Member, MemberAsTrainer), new TrainingTitles(_trainingTitles),
                new TrainingOffers(_trainingTitles, _trainingsOffTheOffer, _withheldTrainings),
                new TrainerPages(_trainersWithoutAPage),
                new ExclusionRefundQuery(context), new EnrollmentRefundQuery(context), new FeedbackInvitationQuery(context), new FixedClock(Now))
            .Handle(new GetEnrollmentsByCurrentParticipantQuery(), CancellationToken.None);
    }

    /// <summary>Reads the first page of the roster of one of the trainer's sessions, as its query handler does.</summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <returns>The participants, or <see langword="null"/> when the trainer has no such session.</returns>
    public async Task<PagedResult<SessionParticipantDto>?> GetParticipantsAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();

        return await new GetParticipantsByTrainingSessionIdQueryHandler(
                context, new SignedInUser(Caller, CallerAccount), _accounts, new FixedClock(Now),
                new TrainingTitles(_trainingTitles), new ExclusionRefundQuery(context))
            .Handle(new GetParticipantsByTrainingSessionIdQuery { TrainingSessionId = trainingSessionId }, CancellationToken.None);
    }

    /// <summary>Read the session's evaluations through the owner-scoped query handler.</summary>
    public async Task<SessionEvaluationsDto?> GetEvaluationsAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();
        return await new GetEvaluationsByTrainingSessionIdQueryHandler(
                context, new SignedInUser(Caller, CallerAccount), _accounts, new FixedClock(Now))
            .Handle(new GetEvaluationsByTrainingSessionIdQuery { TrainingSessionId = trainingSessionId }, CancellationToken.None);
    }

    /// <summary>Reads the attendance sheet of one day of the caller's sessions, as its query handler does.</summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>The sheet, or <see langword="null"/> when the caller has none for that day.</returns>
    public async Task<AttendanceSheetDto?> GetAttendanceSheetAsync(Guid trainingSessionId, Guid trainingOccurrenceId)
    {
        await using var context = _store.OpenSession();

        return await new GetAttendanceSheetByTrainingOccurrenceIdQueryHandler(
                context, new SignedInUser(Caller, CallerAccount), _accounts, new FixedClock(Now))
            .Handle(
                new GetAttendanceSheetByTrainingOccurrenceIdQuery
                {
                    TrainingSessionId = trainingSessionId,
                    TrainingOccurrenceId = trainingOccurrenceId
                },
                CancellationToken.None);
    }

    /// <summary>Runs a read-only preview in its own context.</summary>
    public async Task<OccurrencePreviewDto?> PreviewAsync(Guid id, OccurrencePreviewRequest request)
    {
        await using var context = _store.OpenSession();

        return await new GetOccurrencePreviewByTrainingSessionIdQueryHandler(context, new SignedInUser(Caller, CallerAccount))
            .Handle(new GetOccurrencePreviewByTrainingSessionIdQuery(id, request), CancellationToken.None);
    }

    /// <summary>Reads the first page of the caller's sessions of a training, as its query handler does.</summary>
    /// <param name="trainingId">The training.</param>
    /// <returns>The page.</returns>
    public async Task<PagedResult<TrainingSessionDto>> GetTrainingSessionsAsync(Guid trainingId)
    {
        await using var context = _store.OpenSession();

        return await new GetTrainingSessionsByTrainingIdQueryHandler(
                context, new SignedInUser(Caller, CallerAccount), new FixedClock(Now))
            .Handle(new GetTrainingSessionsByTrainingIdQuery { TrainingId = trainingId }, CancellationToken.None);
    }

    /// <summary>Reads the first page of a training's offered sessions, as anybody would.</summary>
    /// <param name="trainingId">The training.</param>
    /// <returns>The page.</returns>
    public async Task<PagedResult<OfferedSessionDto>> GetOfferedSessionsAsync(Guid trainingId)
    {
        await using var context = _store.OpenSession();

        return await new GetOfferedSessionsByTrainingIdQueryHandler(context, new FixedClock(Now))
            .Handle(new GetOfferedSessionsByTrainingIdQuery { TrainingId = trainingId }, CancellationToken.None);
    }

    /// <summary>
    /// Stores the session <see cref="Member"/> waited for in vain and the next one of its training, and moves the
    /// clock ten days before that one opens (ADR 0213).
    /// </summary>
    /// <param name="served">Whether a seat is held for them there.</param>
    /// <returns>The training and both sessions.</returns>
    public Task<(Guid Training, Guid Earlier, Guid Next)> WaitingPriorityAsync(bool served)
    {
        Now = Priorities.Start;
        return PublishedSessions.WaitingPriorityAsync(_store, Member, served);
    }

    /// <summary>
    /// Stores the full session <see cref="Member"/> waits for, beside a seat they have just left without an answer in
    /// another one, and moves the clock there before any worker saw it (WAI-16).
    /// </summary>
    /// <returns>The full session.</returns>
    public Task<Guid> WaitedForBesideASilenceAsync()
    {
        Now = PublishedSessions.AfterTheSilence;
        return PublishedSessions.WaitedForBesideASilenceAsync(_store, Member);
    }

    /// <summary>Reads what the member waits for in a session, as its query handler does.</summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <returns>Their request, and whether enrollment has closed.</returns>
    public async Task<WaitingListDto> GetWaitingEntryAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();

        return await new GetWaitingEntryByTrainingSessionIdQueryHandler(
                new WaitingEntryQuery(context), new SignedInMember(Member, MemberAsTrainer), new FixedClock(Now))
            .Handle(new GetWaitingEntryByTrainingSessionIdQuery { TrainingSessionId = trainingSessionId }, CancellationToken.None);
    }

    /// <summary>Reads the priority the member has in a training, as its query handler does.</summary>
    /// <param name="trainingId">The training.</param>
    /// <returns>The held seat or the oldest request, or <see langword="null"/> when they have neither.</returns>
    public async Task<WaitingPriorityDto?> GetWaitingPriorityAsync(Guid trainingId)
    {
        await using var context = _store.OpenSession();

        return await new GetWaitingPriorityByTrainingIdQueryHandler(
                new WaitingEntryQuery(context), new SignedInMember(Member, MemberAsTrainer), new FixedClock(Now))
            .Handle(new GetWaitingPriorityByTrainingIdQuery { TrainingId = trainingId }, CancellationToken.None);
    }

    /// <summary>Stores the member's enrollment in a session canceled before it began.</summary>
    public Task<Guid> ACanceledEnrollmentAsync() => PublishedSessions.CanceledEnrollmentAsync(_store, Member);

    /// <summary>The member changed session after the refund deadline of the one they left (FIN-28).</summary>
    public Task<(Guid Left, Guid Held)> TransferredTooLateAsync() => PublishedSessions.TransferredTooLateAsync(_store, Member);

    /// <summary>
    /// Stores a class the member missed and another session of the same training, whose trainer becomes
    /// <see cref="Caller"/>, and moves the clock to the next day (ADR 0200).
    /// </summary>
    /// <param name="onsiteSeats">The seats of the host room.</param>
    /// <param name="reported">Whether the member reported beforehand that they would miss the class.</param>
    /// <returns>Both classes.</returns>
    public async Task<MakeUpScene> MissedClassAsync(int onsiteSeats = 10, bool reported = true)
    {
        var scene = await PublishedSessions.MissedClassAsync(_store, Member, onsiteSeats, reported: reported);
        Caller = scene.HostTrainer;
        Now = scene.Asked;
        NameTraining(scene.Training, "Advanced C#");

        return scene;
    }

    /// <summary>Stores another session of the training of the missed class, whose trainer becomes <see cref="Caller"/>.</summary>
    /// <param name="scene">The missed class.</param>
    /// <param name="delivery">How it is given, in a room of ten and remotely when omitted. Its minimum is two.</param>
    /// <param name="opensInDays">How many days after <see cref="Moments.Now"/> its enrollment opens, a week before when omitted.</param>
    /// <returns>The missed class, with that session as its host.</returns>
    public async Task<MakeUpScene> AnotherHostAsync(MakeUpScene scene, DeliveryConfiguration? delivery = null, int opensInDays = -7)
    {
        var elsewhere = await PublishedSessions.AnotherHostAsync(_store, scene, delivery: delivery, opensInDays: opensInDays);
        Caller = elsewhere.HostTrainer;

        return elsewhere;
    }

    /// <summary>Stores that the member missed the next class of their session as well, and moves the clock to the day after it.</summary>
    /// <param name="scene">The first class missed.</param>
    /// <returns>The same scene, with the next class missed.</returns>
    public async Task<MakeUpScene> MissTheNextClassAsync(MakeUpScene scene)
    {
        var next = await PublishedSessions.MissTheNextClassAsync(_store, scene, Member);
        Now = next.Asked;

        return next;
    }

    /// <summary>Reads a stored make-up.</summary>
    /// <param name="makeUpId">The make-up.</param>
    /// <returns>The make-up, or <see langword="null"/> when none was stored.</returns>
    public async Task<MakeUp?> ReadMakeUpAsync(Guid makeUpId)
    {
        await using var context = _store.OpenSession();

        return await new MakeUpRepository(context).GetByIdAsync(MakeUpId.Create(makeUpId));
    }

    /// <summary>Reads what is open for the trainings <see cref="Caller"/> gives.</summary>
    /// <returns>The first page.</returns>
    public async Task<PagedResult<MakeUpRequestDto>> GetMakeUpRequestsAsync()
    {
        await using var context = _store.OpenSession();

        return await new GetMakeUpRequestsByCurrentTrainerQueryHandler(MakeUpsOf(context), new SignedInUser(Caller, CallerAccount))
            .Handle(new GetMakeUpRequestsByCurrentTrainerQuery(new PageRequest()), CancellationToken.None);
    }

    /// <summary>Reads the classes the member may wish for.</summary>
    /// <param name="enrollmentId">Their enrollment.</param>
    /// <param name="missed">The missed class.</param>
    /// <returns>The first page, or <see langword="null"/> when the class is not theirs.</returns>
    public async Task<PagedResult<MakeUpClassDto>?> GetMakeUpClassesAsync(Guid enrollmentId, Guid missed)
    {
        await using var context = _store.OpenSession();

        return await new GetMakeUpClassesByMissedOccurrenceQueryHandler(MakeUpsOf(context), new SignedInMember(Member, MemberAsTrainer))
            .Handle(new GetMakeUpClassesByMissedOccurrenceQuery(enrollmentId, missed, new PageRequest()), CancellationToken.None);
    }

    private MakeUpQuery MakeUpsOf(SchedulingDbContext context)
        => new(context, new TrainingTitles(_trainingTitles), _accounts, new FixedClock(Now));

    /// <summary>Stores a weekly session of <see cref="Caller"/> from now on, with the member enrolled in it.</summary>
    /// <returns>The session and the enrollment.</returns>
    public async Task<(Guid Session, Guid Enrollment)> EnrolledWeeklyAsync()
    {
        var (session, enrollment, trainer) = await PublishedSessions.WeeklyAsync(_store, Member);
        Caller = trainer;
        return (session, enrollment);
    }

    /// <summary>Two open sessions of the same training.</summary>
    /// <param name="refundEndsFirst">Whether the first can still be left after its refund deadline.</param>
    /// <returns>Both sessions.</returns>
    public Task<(Guid Source, Guid Destination)> TransferSessionsAsync(bool refundEndsFirst = false)
        => PublishedSessions.TransferSessionsAsync(_store, refundEndsFirst: refundEndsFirst);

    /// <summary>The same, when the first is weekly and its trainer is <see cref="Caller"/>.</summary>
    public async Task<(Guid Source, Guid Destination)> WeeklyTransferSessionsAsync()
    {
        var sessions = await PublishedSessions.TransferSessionsAsync(_store, weekly: true);
        Caller = (await ReadSessionAsync(sessions.Source))!.TrainerId;
        return sessions;
    }

    /// <summary>Two appointments fifteen minutes apart in different cities.</summary>
    public Task<(Guid Morning, Guid Afternoon)> ShortTripAsync() => PublishedSessions.ShortTripAsync(_store);

    /// <summary>One of two occurrences was delivered before cancellation or completion.</summary>
    public Task<Guid> APartlyDeliveredEnrollmentAsync(bool canceled)
        => PublishedSessions.PartlyDeliveredEnrollmentAsync(_store, Member, canceled);

    /// <summary>Reads an enrollment back through a session of its own.</summary>
    /// <param name="enrollmentId">The enrollment to read.</param>
    /// <returns>The enrollment as stored, or <see langword="null"/>.</returns>
    public async Task<Enrollment?> ReadEnrollmentAsync(Guid enrollmentId)
    {
        await using var context = _store.OpenSession();

        return await new EnrollmentRepository(context).GetByIdAsync(EnrollmentId.Create(enrollmentId));
    }

    /// <summary>Reads a session back through a session of its own.</summary>
    /// <param name="trainingSessionId">The session to read.</param>
    /// <returns>The session as stored, or <see langword="null"/>.</returns>
    public async Task<TrainingSession?> ReadSessionAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(trainingSessionId));
    }

    /// <summary>
    /// Completes a session as the attendance worker does once every one of its days has an outcome,
    /// without going through the sheets (ADR 0145).
    /// </summary>
    /// <param name="trainingSessionId">The session to complete.</param>
    /// <returns>A task that completes once the session is stored completed.</returns>
    public async Task CompleteAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(trainingSessionId)))!;
        session.Complete([.. session.Occurrences.Select(occurrence => occurrence.Id)]).ShouldBeSuccess();
        await context.SaveChangesAsync();
    }

    /// <summary>One pass at <see cref="Now"/> of the worker that asks participants to confirm (NOT-34).</summary>
    public Task InviteToReconfirmAsync() => PublishedSessions.InviteToReconfirmAsync(_store, Now);

    /// <summary>
    /// Postpones one occurrence of a session without a new date at <see cref="Now"/>, as its trainer
    /// does (ADR 0183).
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="occurrenceId">The occurrence that loses its date.</param>
    /// <returns>A task that completes once the postponement is stored.</returns>
    public Task PostponeWithoutDateAsync(Guid trainingSessionId, Guid occurrenceId)
        => PublishedSessions.PostponeWithoutDateAsync(_store, trainingSessionId, occurrenceId, Now);

    /// <summary>
    /// Gives one occurrence to a colleague at <see cref="Now"/>, and stores its absence reported again, as a
    /// version before ADR 0214 allowed.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="occurrenceId">The occurrence.</param>
    /// <param name="colleague">The colleague who accepted it.</param>
    /// <returns>A task that completes once the session is stored.</returns>
    public Task LeaveCoverUnansweredAsync(Guid trainingSessionId, Guid occurrenceId, TrainerId colleague)
        => PublishedSessions.LeaveCoverUnansweredAsync(_store, trainingSessionId, occurrenceId, colleague, Now);

    /// <summary>Asks a colleague to teach one occurrence at <see cref="Now"/>, and lets them decline.</summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="occurrenceId">The occurrence.</param>
    /// <returns>A task that completes once the answer is stored.</returns>
    public Task DeclineCoverAsync(Guid trainingSessionId, Guid occurrenceId)
        => PublishedSessions.DeclineCoverAsync(_store, trainingSessionId, occurrenceId, Now);

    /// <summary>Takes the training of a session with participants off the offer at <see cref="Now"/> (ADR 0118).</summary>
    /// <param name="trainingSessionId">The session, kept for the participants it has.</param>
    /// <returns>A task that completes once the session is stored kept.</returns>
    public Task KeepForItsParticipantsAsync(Guid trainingSessionId)
        => PublishedSessions.KeepForItsParticipantsAsync(_store, trainingSessionId, Now);

    /// <summary>Reads a calendar back through a session of its own.</summary>
    /// <param name="trainerId">The trainer whose calendar to read.</param>
    /// <returns>The calendar as stored, or <see langword="null"/>.</returns>
    public async Task<TrainerCalendar?> ReadCalendarAsync(TrainerId trainerId)
    {
        await using var context = _store.OpenSession();

        return await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainerId);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _store.DisposeAsync();

    private sealed class TrainingOwners(Dictionary<Guid, TrainerId> owners) : ITrainingOwnerQuery
    {
        public Task<Guid?> GetOwnerIdAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(owners.GetValueOrDefault(trainingId)?.Value);
    }

    private sealed class IndicativePrices(Dictionary<Guid, SuggestedTrainingPrice> prices) : ITrainingIndicativePriceQuery
    {
        public Task<SuggestedTrainingPrice?> FindIndicativePriceAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(prices.GetValueOrDefault(trainingId));
    }

    private sealed class CatalogOffer(bool isOnOffer) : ITrainingOffer
    {
        public Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(isOnOffer);
    }

    // The account answers who acted; the trainer, whose session it is. Scheduling never asks the
    // first for the second, and the two are different values here so a mix-up cannot pass.
    private sealed class SignedInUser(TrainerId trainerId, UserId account) : ICurrentUserService
    {
        public Guid UserId => account.Value;

        public bool CanActForCenter => false;
        public bool IsTrainer => true;

        public Guid TrainerId => trainerId.Value;
    }

    // The Catalog's answer to which trainings anybody can open: those it still holds, unless a test
    // took one off the offer.
    private sealed class TrainingOffers(Dictionary<Guid, string> titles, HashSet<Guid> offTheOffer, HashSet<Guid> withheld)
        : ITrainingOfferQuery
    {
        public Task<bool> IsOnOfferAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(titles.ContainsKey(trainingId) && !offTheOffer.Contains(trainingId));

        public Task<IReadOnlySet<Guid>> FindOnOfferAsync(
            IReadOnlyCollection<Guid> trainingIds,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<Guid>>(
                trainingIds.Where(id => titles.ContainsKey(id) && !offTheOffer.Contains(id)).ToHashSet());

        public Task<IReadOnlySet<Guid>> FindWithheldAsync(
            IReadOnlyCollection<Guid> trainingIds,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<Guid>>(
                trainingIds.Where(id => titles.ContainsKey(id) && withheld.Contains(id)).ToHashSet());
    }

    private sealed class TrainerPages(HashSet<Guid> withoutAPage) : ITrainerPublicPageQuery
    {
        public Task<IReadOnlySet<Guid>> FindWithPublicPageAsync(
            IReadOnlyCollection<Guid> trainerIds,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<Guid>>(trainerIds.Where(id => !withoutAPage.Contains(id)).ToHashSet());
    }

    private sealed class TrainingPrerequisites(Dictionary<Guid, string> prerequisites) : ITrainingPrerequisitesQuery
    {
        public Task<string?> FindPrerequisitesAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(prerequisites.GetValueOrDefault(trainingId));
    }

    private sealed class TrainingTitles(Dictionary<Guid, string> titles) : ITrainingTitleQuery
    {
        public Task<IReadOnlyDictionary<Guid, string>> FindTitlesAsync(
            IReadOnlyCollection<Guid> trainingIds,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                trainingIds.Where(titles.ContainsKey).ToDictionary(trainingId => trainingId, trainingId => titles[trainingId]));
    }

    private sealed class SignedInMember(UserId account, TrainerId? asTrainer, bool forCenter = false) : ICurrentUserService
    {
        public Guid UserId => account.Value;

        public bool CanActForCenter => forCenter;
        public bool IsTrainer => asTrainer is not null;

        public Guid TrainerId => asTrainer?.Value
                                 ?? throw new InvalidOperationException("The member offers no training.");
    }

    private sealed class Verification(bool isVerified) : IParticipantVerification
    {
        public Task<bool> IsVerifiedAsync(UserId participant, CancellationToken cancellationToken = default)
            => Task.FromResult(isVerified);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FailingUnitOfWork(Exception exception) : ISchedulingUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => Task.FromException<int>(exception);
    }

    /// <summary>Simulate the settlement worker against an open sheet after the seven-day wait.</summary>
    public async Task PresumeAsync(Guid day)
    {
        await using var context = _store.OpenSession();
        var sheets = new AttendanceSheetRepository(context);
        var sheet = await sheets.GetByOccurrenceAsync(TrainingOccurrenceId.Create(day));
        sheet!.PresumeGiven(Now).ShouldBeSuccess();
        sheets.Update(sheet);
        await context.SaveChangesAsync();
    }

    /// <summary>Read declarations in a fresh scope as the current trainer.</summary>
    public async Task<PagedResult<AbsenceReportDto>?> GetAbsenceReportsAsync(Guid sessionId, Guid dayId)
    {
        await using var context = _store.OpenSession();
        return await new GetAbsenceReportsByOccurrenceQueryHandler(
                context, new SignedInUser(Caller, CallerAccount), _accounts, new FixedClock(Now))
            .Handle(new GetAbsenceReportsByOccurrenceQuery { TrainingSessionId = sessionId, TrainingOccurrenceId = dayId },
                CancellationToken.None);
    }

    /// <summary>Read the queue as a trainer or the administration.</summary>
    public async Task<PagedResult<AbsenceReportDto>> GetPendingAbsencesAsync()
    {
        await using var context = _store.OpenSession();
        return await new GetPendingAbsencesByCurrentAdministratorQueryHandler(context, _accounts, new FixedClock(Now),
                ActingForCenter ? new SignedInMember(Administrator, null, true) : new SignedInUser(Caller, CallerAccount))
            .Handle(new GetPendingAbsencesByCurrentAdministratorQuery(), CancellationToken.None);
    }

    /// <summary>Read the queue as a trainer or the administration.</summary>
    public async Task<PagedResult<PendingReviewDto>> GetPendingReviewsAsync()
    {
        await using var context = _store.OpenSession();
        return await new GetPendingReviewsByCurrentAdministratorQueryHandler(context, _accounts, new FixedClock(Now),
                ActingForCenter ? new SignedInMember(Administrator, null, true) : new SignedInUser(Caller, CallerAccount))
            .Handle(new GetPendingReviewsByCurrentAdministratorQuery(), CancellationToken.None);
    }

    /// <summary>Reads the trainer's private detail through its query handler.</summary>
    public async Task<TrainingSessionDto?> SessionDetailAsync(Guid id)
    {
        await using var context = _store.OpenSession();
        return await new GetTrainingSessionByIdQueryHandler(
                context, new SignedInUser(Caller, CallerAccount), new FixedClock(Now))
            .Handle(new GetTrainingSessionByIdQuery(id), CancellationToken.None);
    }
}
