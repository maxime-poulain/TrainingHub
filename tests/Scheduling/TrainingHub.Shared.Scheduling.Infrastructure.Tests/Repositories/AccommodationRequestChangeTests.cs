using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// A participant's practical needs, asked for, read and deleted against a database. Each stack runs
/// these facts through its own use cases (ADR 0202).
/// </summary>
public abstract class AccommodationRequestChangeTests : IAsyncLifetime
{
    private readonly Mock<ICurrentUserService> _user = new();
    private readonly TrainerId _colleague = TrainerId.Generate();
    private readonly UserId _member = UserId.Generate();
    private SchedulingStore _store = null!;
    private TrainingSession _session = null!;
    private TrainingOccurrence[] _days = [];
    private Enrollment _enrollment = null!;

    /// <summary>The caller, set per fact.</summary>
    protected ICurrentUserService Caller => _user.Object;

    /// <summary>The accounts known, and their names.</summary>
    protected RosterAccounts Accounts { get; } = new();

    /// <summary>The instant the use case reads.</summary>
    protected TimeProvider Clock { get; private set; } = new FixedClock(Moments.Now);

    /// <summary>One participant in a hybrid session of two days, the second taught by a replacement.</summary>
    public Task InitializeAsync() => StoreAsync(Sessions.PublishedOverTwoDays());

    private async Task StoreAsync(PlannedSession planned)
    {
        _store = await SchedulingStore.CreateAsync();
        var (session, calendar) = planned;
        var substitute = TrainerCalendar.OpenFor(_colleague);
        _session = session;
        _days = [.. session.Occurrences.OrderBy(day => day.Schedule.StartsAt)];
        _enrollment = PublishedSessions.Enroll(session, _member);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, substitute, UserId.Generate(), [_days[1].Id], Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, substitute, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [calendar.Id] = calendar }, Moments.Now, UserId.Generate()).ShouldBeSuccess();
        await using var seed = _store.OpenSession();
        seed.TrainerCalendars.AddRange(calendar, substitute);
        seed.TrainingSessions.Add(session);
        seed.Enrollments.Add(_enrollment);
        await seed.SaveChangesAsync();
        Accounts.Register(_member.Value, "Ada", "Lovelace");
        SignIn(_member);
    }

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>ENR-85. A request is stored with its consent, replaced by the next one, then gone from the row.</summary>
    [Fact]
    public async Task ARequest_IsStoredReplacedAndDeleted()
    {
        (await AskAsync(["ExtraBreaks", "StepFreeAccess", "ExtraBreaks"])).ShouldBeSuccess();

        var first = await OwnAsync();
        first!.Needs.Should().Equal("StepFreeAccess", "ExtraBreaks");
        first.ConsentedAt.Should().Be(Moments.Now);

        Clock = new FixedClock(Moments.Now.AddDays(1));
        (await AskAsync(["LargePrint"])).ShouldBeSuccess();

        var second = await OwnAsync();
        second!.Needs.Should().Equal("LargePrint");
        second.ConsentedAt.Should().Be(Moments.Now.AddDays(1), "a change is a new agreement");

        (await RunDeleteAsync(_enrollment.Id.Value)).ShouldBeSuccess();
        (await RunDeleteAsync(_enrollment.Id.Value)).ShouldBeSuccess();

        (await OwnAsync()).Should().BeNull();
        (await StoredAsync()).Should().BeNull("a withdrawn request leaves nothing in the row");
    }

    /// <summary>ENR-85. A refusal says why and stores nothing.</summary>
    [Fact]
    public async Task ARefusedRequest_StoresNothing()
    {
        (await AskAsync(["LargePrint"], consent: false)).ShouldContainError(EnrollmentErrorCodes.AccommodationConsentRequired);
        (await AskAsync(["LargePrint", "I use a wheelchair"])).ShouldContainError(EnrollmentErrorCodes.UnknownAccommodationNeed);
        (await AskAsync([])).ShouldContainError(EnrollmentErrorCodes.NoAccommodationNeed);

        (await StoredAsync()).Should().BeNull();
    }

    /// <summary>ENR-86, ENR-88. Only a confirmed enrollment with a class left has something to accommodate.</summary>
    [Fact]
    public async Task ARequest_ComesTooLateOnceTheClassesAreOver()
    {
        Clock = new FixedClock(_days[1].Schedule.EndsAt);

        (await AskAsync(["LargePrint"])).ShouldContainError(EnrollmentErrorCodes.NothingToAccommodate);

        (await StoredAsync()).Should().BeNull();
    }

    /// <summary>
    /// ENR-88. Somebody else's enrollment is not found, and neither is one's own once the account is
    /// erased, although its access token still opens the door.
    /// </summary>
    /// <param name="erased">Whether the caller owned the enrollment and erased their account.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SomebodyWithoutTheEnrollment_IsToldItDoesNotExist(bool erased)
    {
        if (erased)
        {
            Accounts.Erase(_member.Value);
        }
        else
        {
            var stranger = UserId.Generate();
            Accounts.Register(stranger.Value, "Grace", "Hopper");
            SignIn(stranger);
            (await RunDeleteAsync(_enrollment.Id.Value)).ShouldContainError(ErrorCodes.NotFound);
        }

        (await AskAsync(["LargePrint"])).ShouldContainError(ErrorCodes.NotFound);

        (await StoredAsync()).Should().BeNull();
    }

    /// <summary>A stored need outside the list fails the read by its column, without repeating what the row says.</summary>
    [Fact]
    public async Task AStoredNeedOutsideTheList_FailsTheRead()
    {
        await _store.ExecuteAsync(
            $"UPDATE Enrollment SET AccommodationRequest = {"{\"needs\":[\"Wheelchair\"],\"consentedAt\":\"2027-03-01T08:00:00+00:00\"}"}");

        var read = async () => await OwnAsync();

        (await read.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("AccommodationRequest").And.NotContain("Wheelchair");
    }

    /// <summary>A competing write is answered as a conflict, and nothing is stored.</summary>
    [Fact]
    public async Task ACompetingChange_IsAConflict()
    {
        var unitOfWork = new Mock<ISchedulingUnitOfWork>();
        unitOfWork.Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyConflictException("Changed meanwhile.", new InvalidOperationException()));
        await using var context = _store.OpenSession();

        (await RequestAsync(context, unitOfWork.Object, _enrollment.Id.Value, ["LargePrint"], true))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);

        (await StoredAsync()).Should().BeNull();
    }

    /// <summary>
    /// ENR-87. The responsible trainer and the administration read every class, a replacement the one
    /// they teach, and any other trainer nothing, not even that there is a request.
    /// </summary>
    [Fact]
    public async Task Requests_AreReadByWhoeverMustActOnThem()
    {
        (await AskAsync(["StepFreeAccess"])).ShouldBeSuccess();

        SignIn(UserId.Generate(), _session.TrainerId);
        var responsible = (await ReadAsync(false))!.Items.Should().ContainSingle().Subject;
        responsible.EnrollmentId.Should().Be(_enrollment.Id.Value);
        (responsible.Firstname, responsible.Lastname).Should().Be(("Ada", "Lovelace"));
        responsible.Needs.Should().Equal("StepFreeAccess");
        responsible.RequestedAt.Should().Be(Moments.Now);
        responsible.Classes.Select(day => day.OccurrenceId).Should().Equal(_days.Select(day => day.Id.Value));
        responsible.Classes.Should().OnlyContain(day => day.Seat == "Onsite" && !day.AwaitsNewDate && !day.PlaceChanged);

        SignIn(UserId.Generate(), _colleague);
        (await ReadAsync(false))!.Items.Should().ContainSingle()
            .Which.Classes.Should().ContainSingle().Which.OccurrenceId.Should().Be(_days[1].Id.Value);
        (await SlotsAsync(false)).Should().ContainSingle().Which.AccommodationRequests.Should().Be(1);

        SignIn(UserId.Generate(), TrainerId.Generate());
        (await ReadAsync(false)).Should().BeNull();

        SignIn(UserId.Generate());
        (await ReadAsync(true))!.Items.Should().ContainSingle().Which.Classes.Should().HaveCount(2);
        (await SlotsAsync(true)).Select(slot => (slot.AccommodationRequests, slot.AccommodationsToCheck))
            .Should().Equal((1, 0), (1, 0));
    }

    /// <summary>ENR-87. A replacement stops reading once their class is over, the responsible trainer with the last one.</summary>
    [Fact]
    public async Task Requests_AreReadUntilTheClassIsOver()
    {
        (await AskAsync(["ExtraBreaks"])).ShouldBeSuccess();
        SignIn(UserId.Generate(), _session.TrainerId);

        Clock = new FixedClock(_days[0].Schedule.EndsAt);
        (await ReadAsync(false))!.Items.Should().ContainSingle()
            .Which.Classes.Should().ContainSingle().Which.OccurrenceId.Should().Be(_days[1].Id.Value);

        Clock = new FixedClock(_days[1].Schedule.EndsAt);
        var after = await ReadAsync(false);
        after!.Items.Should().BeEmpty();
        after.TotalCount.Should().Be(0);
    }

    /// <summary>
    /// ENR-87. Somebody who makes up a class in another session keeps their request with the session
    /// they enrolled in: whoever organizes the host session neither reads it nor learns that it exists.
    /// </summary>
    [Fact]
    public async Task AGuestsRequest_StaysWithTheSessionTheyEnrolledIn()
    {
        await DisposeAsync();
        _store = await SchedulingStore.CreateAsync();
        var scene = await PublishedSessions.MissedClassAsync(_store, _member);
        Clock = new FixedClock(scene.Asked);
        await using (var context = _store.OpenSession())
        {
            (await RequestAsync(context, new SchedulingUnitOfWork(context), scene.Enrollment, ["StepFreeAccess"], true)).ShouldBeSuccess();
        }

        await PublishedSessions.BookMakeUpAsync(_store, scene, _member);

        SignIn(UserId.Generate(), scene.HostTrainer);
        (await RequestsOfAsync(scene.Host, administration: false))!.Items.Should().BeEmpty("a guest shared nothing with this trainer");
        (await SlotsAsync(false)).Should().ContainSingle().Which.AccommodationRequests.Should().Be(0);
        (await RequestsOfAsync(scene.Session, administration: false)).Should().BeNull("the guest's own session is not theirs");
        (await RequestsOfAsync(scene.Host, administration: true))!.Items.Should().BeEmpty();
        (await RequestsOfAsync(scene.Session, administration: true))!.Items.Should().ContainSingle()
            .Which.EnrollmentId.Should().Be(scene.Enrollment);
    }

    /// <summary>
    /// ENR-89. A class that moves asks for a second look until the participant agrees again, and
    /// neither the class that stayed nor somebody following remotely does.
    /// </summary>
    [Fact]
    public async Task AMovedClass_MarksTheRequestsMadeBefore()
    {
        (await AskAsync(["StepFreeAccess"])).ShouldBeSuccess();
        await MoveDayAsync(0, Moments.Now.AddHours(1));

        SignIn(UserId.Generate(), _session.TrainerId);
        (await ReadAsync(false))!.Items.Single().Classes.Select(day => day.PlaceChanged).Should().Equal(true, false);
        (await SlotsAsync(false)).Select(slot => slot.AccommodationsToCheck).Should().Equal(1, 0);

        SignIn(_member);
        Clock = new FixedClock(Moments.Now.AddHours(2));
        (await AskAsync(["StepFreeAccess"])).ShouldBeSuccess();

        SignIn(UserId.Generate(), _session.TrainerId);
        (await ReadAsync(false))!.Items.Single().Classes.Should().OnlyContain(day => !day.PlaceChanged);
        (await SlotsAsync(false)).Should().OnlyContain(slot => slot.AccommodationsToCheck == 0 && slot.AccommodationRequests == 1);
    }

    /// <summary>ENR-89. Somebody who follows the moved class remotely comes to no room.</summary>
    [Fact]
    public async Task AMovedClass_FollowedRemotely_NeedsNoSecondLook()
    {
        (await AskAsync(["CaptionsOrWrittenSupport"])).ShouldBeSuccess();
        await ChangeAsync((session, _, enrollment) => EnrollmentDomainService.ChangeSeat(
            session, enrollment, _days[0].Id, DeliveryChoice.Remote, Moments.Now));
        await MoveDayAsync(0, Moments.Now.AddHours(1));

        SignIn(UserId.Generate(), _session.TrainerId);
        var first = (await ReadAsync(false))!.Items.Single().Classes[0];
        (first.Seat, first.PlaceChanged).Should().Be(("Remote", false));
        (await SlotsAsync(false)).Should().OnlyContain(slot => slot.AccommodationsToCheck == 0);
    }

    /// <summary>
    /// ENR-87, ENR-89. A class missed on break needs nothing arranged, so its replacement trainer reads
    /// nothing and a new place asks for no second look. An early return shows both again.
    /// </summary>
    [Fact]
    public async Task ABreak_HidesTheRequestForTheClassesMissed_UntilAnEarlyReturn()
    {
        await DisposeAsync();
        await StoreAsync(Sessions.PublishedWeekly(3));
        (await AskAsync(["StepFreeAccess"])).ShouldBeSuccess();
        await ChangeAsync((session, _, enrollment) => Breaks.Take(session, enrollment, missed: 1, back: 2));
        await MoveDayAsync(1, Moments.Now.AddHours(1));

        SignIn(UserId.Generate(), _session.TrainerId);
        (await ReadAsync(false))!.Items.Should().ContainSingle()
            .Which.Classes.Select(day => day.OccurrenceId).Should().Equal(_days[0].Id.Value, _days[2].Id.Value);
        (await SlotsAsync(false)).Select(slot => (slot.AccommodationRequests, slot.AccommodationsToCheck))
            .Should().Equal((1, 0), (0, 0), (1, 0));
        SignIn(UserId.Generate(), _colleague);
        (await ReadAsync(false))!.Items.Should().BeEmpty("they teach the class missed alone");
        (await StoredAsync()).Should().NotBeNull("a break keeps the seat, so it keeps the request");

        await ChangeAsync((session, _, enrollment) =>
            EnrollmentDomainService.ReturnFromBreak(session, enrollment, Moments.Now.AddHours(2)));

        (await ReadAsync(false))!.Items.Should().ContainSingle().Which.Classes.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new { OccurrenceId = _days[1].Id.Value, Seat = "Onsite", PlaceChanged = true });
        (await SlotsAsync(false)).Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new { AccommodationRequests = 1, AccommodationsToCheck = 1 });
    }

    /// <summary>ENR-88. A canceled session shows nobody anything.</summary>
    [Fact]
    public async Task ACanceledSession_ShowsNoRequest()
    {
        (await AskAsync(["LargePrint"])).ShouldBeSuccess();
        await ChangeAsync((session, calendar, enrollment) =>
            TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now))
                .Bind(() => EnrollmentDomainService.CancelWithItsSession(session, enrollment)));

        SignIn(UserId.Generate(), _session.TrainerId);
        (await ReadAsync(false)).Should().BeNull();
        (await ReadAsync(true)).Should().BeNull();
        (await StoredAsync()).Should().BeNull();
    }

    /// <summary>Asks for accommodations through this stack.</summary>
    protected abstract Task<Result> RequestAsync(
        SchedulingDbContext context, ISchedulingUnitOfWork unitOfWork, Guid enrollmentId, IReadOnlyList<string> needs, bool consent);

    /// <summary>Withdraws the request through this stack.</summary>
    protected abstract Task<Result> DeleteAsync(SchedulingDbContext context, ISchedulingUnitOfWork unitOfWork, Guid enrollmentId);

    /// <summary>Reads a session's requests through this stack.</summary>
    protected abstract Task<PagedResult<AccommodationRequestDto>?> ReadAsync(SchedulingDbContext context, Guid sessionId, bool administration);

    private void SignIn(UserId account, TrainerId? trainer = null)
    {
        _user.SetupGet(user => user.UserId).Returns(account.Value);
        if (trainer is not null)
        {
            _user.SetupGet(user => user.TrainerId).Returns(trainer.Value);
        }
    }

    private async Task<Result> AskAsync(IReadOnlyList<string> needs, bool consent = true)
    {
        await using var context = _store.OpenSession();
        return await RequestAsync(context, new SchedulingUnitOfWork(context), _enrollment.Id.Value, needs, consent);
    }

    private async Task<Result> RunDeleteAsync(Guid enrollmentId)
    {
        await using var context = _store.OpenSession();
        return await DeleteAsync(context, new SchedulingUnitOfWork(context), enrollmentId);
    }

    private Task<PagedResult<AccommodationRequestDto>?> ReadAsync(bool administration)
        => RequestsOfAsync(_session.Id.Value, administration);

    private async Task<PagedResult<AccommodationRequestDto>?> RequestsOfAsync(Guid sessionId, bool administration)
    {
        await using var context = _store.OpenSession();
        return await ReadAsync(context, sessionId, administration);
    }

    private async Task<IReadOnlyList<ReplacementSlotDto>> SlotsAsync(bool administration)
    {
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        await using var context = _store.OpenSession();
        var page = await new ReplacementScheduleQuery(context, Caller, titles.Object, Clock, Accounts)
            .GetAsync(administration, new PageRequest(), CancellationToken.None);
        return page.Items.Single().Slots;
    }

    // The participant's own read, and the CQRS projection of the same row.
    private async Task<OwnAccommodationsDto?> OwnAsync()
    {
        await using var context = _store.OpenSession();
        var mapped = (await context.Enrollments.AsNoTracking().SingleAsync(item => item.Id == _enrollment.Id)).ToDto().Accommodations;
        var projected = (await context.Enrollments.AsNoTracking().Where(item => item.Id == _enrollment.Id)
            .Select(EnrollmentProjections.ToDtoExpression).SingleAsync()).Accommodations;
        projected.Should().BeEquivalentTo(mapped);
        return mapped;
    }

    private async Task<string?> StoredAsync()
    {
        await using var context = _store.OpenSession();
        return await context.Database.SqlQueryRaw<string?>("SELECT AccommodationRequest AS Value FROM Enrollment").SingleAsync();
    }

    private Task MoveDayAsync(int day, DateTimeOffset at) => ChangeAsync((session, calendar, _) =>
        TrainingSessionPlanningDomainService.ChangeVenue(session, calendar, _days[day].Id, Deliveries.Elsewhere(),
            Deliveries.BurstPipe(), UserId.Generate(), at), day == 1 ? _colleague : null);

    private async Task ChangeAsync(Func<TrainingSession, TrainerCalendar, Enrollment, Result> decide, TrainerId? teaching = null)
    {
        await using var context = _store.OpenSession();
        var session = await context.TrainingSessions.SingleAsync();
        var teacher = teaching ?? session.TrainerId;
        var calendar = await context.TrainerCalendars.SingleAsync(item => item.Id == teacher);
        decide(session, calendar, await context.Enrollments.SingleAsync()).ShouldBeSuccess();
        await context.SaveChangesAsync();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
