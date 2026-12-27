using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.DDD.Scheduling.Application.Services.MakeUpServices;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.DDD.Scheduling.Application.Services.TrainerCalendarServices;
using TrainingHub.DDD.Scheduling.Application.Services.AttendanceServices;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Services.FeedbackServices;
using TrainingHub.DDD.Scheduling.Application.Services.OfferedSessionServices;
using TrainingHub.DDD.Scheduling.Application.Services.ReviewServices;
using TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Helpers;

/// <summary>
/// Everything a use case of <see cref="TrainingSessionApplicationService"/> runs against.
/// </summary>
/// <remarks>
/// The repositories and the unit of work are the production ones over a database that lives for
/// one test. What stands in is only what belongs to somebody else: the Catalog's answers to which
/// trainer owns a training and whether it is on offer, the accounts' answers to whether an address
/// is verified and what a holder is called, the caller, and the clock.
/// </remarks>
public sealed class TrainingSessionServiceTestFixture : IAsyncDisposable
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
    private readonly HashSet<Guid> _unverifiedAccounts = [];

    private TrainingSessionServiceTestFixture(SchedulingStore store) => _store = store;

    /// <summary>The day the ready sessions take place on, well after <see cref="Moments.Now"/>.</summary>
    public static DateOnly SessionDay { get; } = new(2027, 3, 15);

    /// <summary>Whether the Catalog answers that a training is on offer; every training is, until a test says otherwise.</summary>
    public bool TrainingsAreOnOffer { get; set; } = true;

    /// <summary>The trainer the use cases run as, until a test says otherwise.</summary>
    public TrainerId Caller { get; private set; } = TrainerId.Generate();

    /// <summary>
    /// The account behind <see cref="Caller"/>: the one that acts, as when it cancels a session,
    /// and never the one that names the trainer.
    /// </summary>
    public UserId CallerAccount { get; private set; } = UserId.Create(Guid.NewGuid());

    /// <summary>The member the enrollment use cases run as, until a test says otherwise.</summary>
    public UserId Member { get; private set; } = UserId.Create(Guid.NewGuid());

    /// <summary>
    /// The trainer the member also is, or <see langword="null"/> while they offer no training.
    /// </summary>
    public TrainerId? MemberAsTrainer { get; set; }

    /// <summary>The instant every use case is judged at, <see cref="Moments.Now"/> until a test moves it.</summary>
    public DateTimeOffset Now { get; set; } = Moments.Now;

    /// <summary>Builds the database the fixture runs against.</summary>
    /// <returns>The fixture.</returns>
    public static async Task<TrainingSessionServiceTestFixture> CreateAsync()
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

    /// <summary>Makes the accounts answer that an account has not proved its address.</summary>
    /// <param name="account">The account.</param>
    public void LeaveUnverified(UserId account)
    {
        ArgumentNullException.ThrowIfNull(account);

        _unverifiedAccounts.Add(account.Value);
    }

    /// <summary>Makes the following enrollment use cases run as another member.</summary>
    /// <returns>That member.</returns>
    public UserId SignInAsAnotherMember()
    {
        MemberAsTrainer = null;
        return Member = UserId.Create(Guid.NewGuid());
    }

    /// <summary>Makes the following use cases run as another trainer.</summary>
    /// <returns>That trainer.</returns>
    public TrainerId SignInAsAnotherTrainer() => Caller = TrainerId.Generate();

    /// <summary>The participant now signs in to teach under the same account.</summary>
    public void SignInAsTheParticipatingTrainer()
    {
        CallerAccount = Member;
        MemberAsTrainer = SignInAsAnotherTrainer();
    }

    /// <summary>Runs a calendar operation in its own request.</summary>
    public async Task<T> RunCalendarAsync<T>(
        Func<ITrainerCalendarApplicationService, Task<T>> useCase, Exception? saveFails = null)
    {
        ArgumentNullException.ThrowIfNull(useCase);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);
        return await useCase(new TrainerCalendarApplicationService(
            new TrainerCalendarRepository(context), new SignedInUser(Caller, CallerAccount), unitOfWork, new FixedClock(Now)));
    }

    /// <summary>Runs one use case in a scope of its own, as a request would.</summary>
    /// <typeparam name="TResult">What the use case answers.</typeparam>
    /// <param name="useCase">The use case.</param>
    /// <param name="saveFails">The exception the save throws, to play a lost race.</param>
    /// <returns>What the use case answered.</returns>
    public async Task<TResult> RunAsync<TResult>(
        Func<ITrainingSessionApplicationService, Task<TResult>> useCase,
        Exception? saveFails = null)
    {
        ArgumentNullException.ThrowIfNull(useCase);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);

        var service = new TrainingSessionApplicationService(
            new TrainingSessionRepository(context),
            new TrainerCalendarRepository(context),
            new TrainingOwners(_trainingOwners),
            new IndicativePrices(_suggestedPrices),
            new CatalogOffer(TrainingsAreOnOffer),
            ActingForCenter ? new SignedInMember(Administrator, null, true) : new SignedInUser(Caller, CallerAccount),
            new FixedClock(Now),
            unitOfWork,
            new EnrollmentRepository(context),
            _accounts,
            new AttendanceSheetRepository(context),
            new TrainingTitles(_trainingTitles),
            new ExclusionRefundQuery(context));

        return await useCase(service);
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

    /// <summary>Runs one enrollment use case as <see cref="Member"/>, in a scope of its own.</summary>
    /// <typeparam name="TResult">What the use case answers.</typeparam>
    /// <param name="useCase">The use case.</param>
    /// <param name="saveFails">The exception the save throws, to play a lost race.</param>
    /// <param name="overtakenBy">What commits just before the first save, which then loses the race.</param>
    /// <returns>What the use case answered.</returns>
    public async Task<TResult> RunAsMemberAsync<TResult>(
        Func<IEnrollmentApplicationService, Task<TResult>> useCase,
        Exception? saveFails = null,
        Func<Task>? overtakenBy = null)
    {
        ArgumentNullException.ThrowIfNull(useCase);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = (saveFails, overtakenBy) switch
        {
            ({ } failure, _) => new FailingUnitOfWork(failure),
            (_, { } rival) => PublishedSessions.Overtaken(context, rival),
            _ => new SchedulingUnitOfWork(context),
        };

        var service = new EnrollmentApplicationService(
            new TrainingSessionRepository(context),
            new AttendanceSheetRepository(context),
            _accounts,
            new EnrollmentRepository(context),
            new MakeUpRepository(context),
            new Verification(_unverifiedAccounts),
            ActingForCenter ? new SignedInMember(Administrator, null, true) : new SignedInMember(Member, MemberAsTrainer),
            new FixedClock(Now),
            unitOfWork,
            new TrainingTitles(_trainingTitles),
            new TrainingPrerequisites(_prerequisites),
            new TrainingOffers(_trainingTitles, _trainingsOffTheOffer, _withheldTrainings),
            new TrainerPages(_trainersWithoutAPage),
            new ExclusionRefundQuery(context),
            new EnrollmentRefundQuery(context),
            new FeedbackInvitationQuery(context),
            new WaitingEntryQuery(context),
            MakeUpsOf(context),
            _accounts);

        return await useCase(service);
    }

    /// <summary>Runs one use case of a make-up class, as its participant or as the trainer, in a scope of its own.</summary>
    /// <typeparam name="TResult">What the use case answers.</typeparam>
    /// <param name="useCase">The use case.</param>
    /// <param name="asTrainer">Whether <see cref="Caller"/> acts instead of <see cref="Member"/>.</param>
    /// <param name="saveFails">The exception the save throws, to play a lost race.</param>
    /// <returns>What the use case answered.</returns>
    public async Task<TResult> RunMakeUpAsync<TResult>(
        Func<IMakeUpApplicationService, Task<TResult>> useCase,
        bool asTrainer = false,
        Exception? saveFails = null)
    {
        ArgumentNullException.ThrowIfNull(useCase);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);
        ICurrentUserService caller = asTrainer ? new SignedInUser(Caller, CallerAccount) : new SignedInMember(Member, MemberAsTrainer);
        var change = new MakeUpChange(new MakeUpRepository(context), new EnrollmentRepository(context), new TrainingSessionRepository(context),
            new AttendanceSheetRepository(context), caller, unitOfWork, new FixedClock(Now));

        return await useCase(new MakeUpApplicationService(change, MakeUpsOf(context), caller));
    }

    private MakeUpQuery MakeUpsOf(SchedulingDbContext context)
        => new(context, new TrainingTitles(_trainingTitles), _accounts, new FixedClock(Now));

    /// <summary>Runs one attendance use case as <see cref="Caller"/>, in a scope of its own.</summary>
    /// <typeparam name="TResult">What the use case answers.</typeparam>
    /// <param name="useCase">The use case.</param>
    /// <param name="saveFails">The exception the save throws, to play a lost race.</param>
    /// <returns>What the use case answered.</returns>
    public async Task<TResult> RunAttendanceAsync<TResult>(
        Func<IAttendanceApplicationService, Task<TResult>> useCase,
        Exception? saveFails = null)
    {
        ArgumentNullException.ThrowIfNull(useCase);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);

        var service = new AttendanceApplicationService(
            new TrainingSessionRepository(context),
            new EnrollmentRepository(context),
            new AttendanceSheetRepository(context),
            new MakeUpRepository(context),
            ActingForCenter ? new SignedInMember(Administrator, null, true) : new SignedInUser(Caller, CallerAccount),
            new FixedClock(Now),
            unitOfWork,
            _accounts,
            new AttendanceLookupRepository(context));

        return await useCase(service);
    }

    /// <summary>Runs one use case of the surveys, as the member who answers or as the trainer who reads.</summary>
    public async Task<TResult> RunFeedbackAsync<TResult>(
        Func<IFeedbackApplicationService, Task<TResult>> useCase, bool asMember = false, Exception? saveFails = null)
    {
        ArgumentNullException.ThrowIfNull(useCase);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);

        return await useCase(new FeedbackApplicationService(
            new FeedbackSurveyRepository(context),
            new FeedbackAnswerRepository(context),
            new RemovedAnswerRepository(context),
            new FeedbackRightRepository(context),
            new EnrollmentRepository(context),
            new AttendanceSheetRepository(context),
            new TrainingSessionRepository(context),
            new TrainingTitles(_trainingTitles),
            asMember ? new SignedInMember(Member, MemberAsTrainer) : new SignedInUser(Caller, CallerAccount),
            new FixedClock(Now),
            unitOfWork));
    }

    /// <summary>Runs one read of the public reviews, as anybody would (ADR 0223).</summary>
    public async Task<TResult> RunReviewsAsync<TResult>(Func<IReviewApplicationService, Task<TResult>> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        await using var context = _store.OpenSession();

        return await read(new ReviewApplicationService(
            new FeedbackAnswerRepository(context),
            new TrainingOffers(_trainingTitles, _trainingsOffTheOffer, _withheldTrainings),
            new TrainerPages(_trainersWithoutAPage)));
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

    /// <summary>Use the administrator account for the next enrollment decision or review.</summary>
    public bool ActingForCenter { get; set; }

    /// <summary>The administrator has no trainer identity or enrollment.</summary>
    public UserId Administrator { get; } = UserId.Generate();

    /// <summary>Correct a mark as a separate account with no trainer identity.</summary>
    public async Task<Result> CorrectMarkAsync(Guid occurrenceId, Guid enrollmentId, AttendanceCorrectionRequest request,
        Exception? saveFails = null)
    {
        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);
        var service = new AttendanceCorrectionApplicationService(new AttendanceSheetRepository(context), unitOfWork,
            new SignedInMember(Administrator, null), new FixedClock(Now));
        return await service.CorrectMarkAsync(occurrenceId, enrollmentId, request);
    }

    /// <summary>Read the private history independently of the trainer's projection.</summary>
    public async Task<AttendanceSheet?> ReadSheetAsync(Guid occurrenceId)
    {
        await using var context = _store.OpenSession();
        return await new AttendanceSheetRepository(context).GetByOccurrenceAsync(TrainingOccurrenceId.Create(occurrenceId));
    }

    /// <summary>Runs the offer's read as anybody would, in a scope of its own.</summary>
    /// <typeparam name="TResult">What the read answers.</typeparam>
    /// <param name="read">The read.</param>
    /// <returns>What the read answered.</returns>
    public async Task<TResult> RunAsVisitorAsync<TResult>(Func<IOfferedSessionApplicationService, Task<TResult>> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        await using var context = _store.OpenSession();

        return await read(new OfferedSessionApplicationService(new TrainingSessionRepository(context), new FixedClock(Now)));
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

    /// <summary>
    /// Reads a session of <see cref="Caller"/> back through the use case, the way a controller does
    /// after a change that answered nothing but its success (ADR 0129).
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <returns>The session as the caller reads it.</returns>
    public async Task<TrainingSessionDto> ReadBackAsync(Guid trainingSessionId)
        => (await RunAsync(service => service.GetByIdAsync(trainingSessionId))).ShouldBeSuccess();

    /// <summary>
    /// A draft of <see cref="Caller"/> that says everything publication asks of the session itself.
    /// </summary>
    /// <returns>The draft, as created.</returns>
    /// <remarks>
    /// One occurrence on <see cref="SessionDay"/>, a hybrid delivery of twelve seats on site and
    /// twenty remote, an enrollment period open at <see cref="Moments.Now"/>, a minimum of four
    /// and a price of 450 euros excluding 21% VAT. The database these tests run against generates
    /// no row version, so the one read at creation stays current.
    /// </remarks>
    public async Task<TrainingSessionDto> AReadyDraftAsync()
    {
        var session = await ReadBackAsync((await RunAsync(service => service.CreateAsync(
            new TrainingSessionCreationRequest { TrainingId = ATrainingOwnedBy(Caller) }))).ShouldBeSuccess());
        (await RunAsync(service => service.PlanOccurrenceAsync(
            session.Id,
            new TrainingOccurrencePlanningRequest { Day = SessionDay, StartsAt = new TimeOnly(9, 0), EndsAt = new TimeOnly(12, 0) })))
            .ShouldBeSuccess();
        (await RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, AHybridDelivery(), session.RowVersion))).ShouldBeSuccess();
        (await RunAsync(service => service.ChangeEnrollmentPeriodAsync(
            session.Id,
            new TrainingSessionEnrollmentPeriodRequest
            {
                OpensOn = new DateOnly(2027, 2, 1),
                OpensAt = new TimeOnly(9, 0),
                ClosesOn = new DateOnly(2027, 3, 10),
                ClosesAt = new TimeOnly(18, 0)
            },
            session.RowVersion))).ShouldBeSuccess();
        (await RunAsync(service => service.ChangeMinimumParticipantsAsync(
            session.Id, 4, session.RowVersion))).ShouldBeSuccess();
        (await RunAsync(service => service.ChangePriceAsync(
            session.Id, new TrainingSessionPriceRequest { AmountExcludingVat = 450m, VatRate = 21 }, session.RowVersion)))
            .ShouldBeSuccess();

        return session;
    }

    /// <summary>A hybrid delivery in Brussels: twelve seats in the room unless told otherwise, and a remote room.</summary>
    /// <param name="onsiteCapacity">The seats of the room.</param>
    /// <param name="roomCode">A managed room when supplied.</param>
    /// <returns>The request.</returns>
    public static TrainingSessionDeliveryRequest AHybridDelivery(int onsiteCapacity = 12, string? roomCode = null)
        => new()
        {
            Mode = DeliveryMode.Hybrid.Name,
            Place = new TrainingLocationParts
            {
                VenueName = "Residence Palace",
                RoomCode = roomCode,
                Street = "Rue de la Loi 16",
                PostalCode = "1000",
                City = "Brussels"
            },
            OnsiteCapacity = onsiteCapacity,
            RemoteRoom = new RemoteAccessParts { Url = "https://meet.example.com/session" }
        };

    /// <summary>A published session of <see cref="Caller"/>, as <see cref="AReadyDraftAsync"/> describes it.</summary>
    /// <returns>The session, as created.</returns>
    public async Task<TrainingSessionDto> APublishedSessionAsync()
    {
        var session = await AReadyDraftAsync();
        (await RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        return session;
    }

    /// <summary>
    /// A published session of <see cref="Caller"/> over two days, <see cref="SessionDay"/> and the
    /// day after, so that a participant may change seat for one of them (ADR 0142).
    /// </summary>
    /// <param name="onsiteCapacity">The seats of the room.</param>
    /// <param name="secondDay">The second day, when it is not the day after the first.</param>
    /// <returns>The session, as created.</returns>
    public async Task<TrainingSessionDto> APublishedSessionOverTwoDaysAsync(int onsiteCapacity = 12, DateOnly? secondDay = null)
    {
        var session = await AReadyDraftAsync();
        (await RunAsync(service => service.PlanOccurrenceAsync(
            session.Id,
            new TrainingOccurrencePlanningRequest { Day = secondDay ?? SessionDay.AddDays(1), StartsAt = new TimeOnly(9, 0), EndsAt = new TimeOnly(12, 0) })))
            .ShouldBeSuccess();
        (await RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, AHybridDelivery(onsiteCapacity), session.RowVersion))).ShouldBeSuccess();
        (await RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        return session;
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

    private sealed class Verification(HashSet<Guid> unverified) : IParticipantVerification
    {
        public Task<bool> IsVerifiedAsync(UserId participant, CancellationToken cancellationToken = default)
            => Task.FromResult(!unverified.Contains(participant.Value));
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

    /// <summary>Use the administrator's account in a separate context.</summary>
    public async Task<Result> CorrectMinutesAsync(Guid occurrenceId, CorrectTaughtMinutesRequest request,
        Exception? saveFails = null)
    {
        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);
        var service = new AttendanceCorrectionApplicationService(new AttendanceSheetRepository(context), unitOfWork,
            new SignedInMember(Administrator, null), new FixedClock(Now));
        return await service.CorrectTaughtMinutesAsync(occurrenceId, request);
    }

    /// <summary>Correct attendance times as a separate account with no trainer identity.</summary>
    public async Task<Result> CorrectTimeAsync(Guid occurrenceId, Guid enrollmentId, CorrectAttendanceTimeRequest request,
        Exception? saveFails = null)
    {
        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);
        var service = new AttendanceCorrectionApplicationService(new AttendanceSheetRepository(context), unitOfWork,
            new SignedInMember(Administrator, null), new FixedClock(Now));
        return await service.CorrectTimeAsync(occurrenceId, enrollmentId, request);
    }
}
