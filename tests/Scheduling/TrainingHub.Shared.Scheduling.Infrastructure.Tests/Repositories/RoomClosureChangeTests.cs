using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// SES-30 to SES-34, NOT-51. Closing rooms, what stays booked in them and what is refused, each request
/// with its own tracked session, just as at the two HTTP boundaries (ADR 0205).
/// </summary>
public class RoomClosureChangeTests : IAsyncLifetime
{
    // The day every session of this class takes place on.
    private static readonly DateOnly ClassDay = DateOnly.FromDateTime(Moments.ScheduleIn(30).StartsAt.Date);
    private static readonly UserId Author = UserId.Generate();

    private readonly Mock<ICurrentUserService> _user = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<IAccountNameStore> _names = new();
    private readonly Mock<IEmailSender> _emails = new();
    private SchedulingStore _store = null!;
    private DateTimeOffset _now = Moments.Now;

    /// <summary>Builds the database and signs the administrator in.</summary>
    public async Task InitializeAsync()
    {
        _store = await SchedulingStore.CreateAsync();
        _user.SetupGet(user => user.UserId).Returns(Author.Value);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) => ids.ToDictionary(id => id, _ => "Advanced C#"));
        _names.Setup(names => names.FindManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, AccountHolderName> { [Author.Value] = new("Ada", "Lovelace") });
    }

    /// <summary>Closes the database.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>SES-30, SES-32. A closure keeps its author and shows what is booked, moving nothing.</summary>
    [Fact]
    public async Task AClosure_ShowsItsAuthorAndTheClassesBooked_WithoutTouchingThem()
    {
        var booked = await BookAsync("BRU-1");
        await BookAsync("GHENT-1");

        var id = (await DeclareAsync([" bru-2 ", "bru-1", "BRU-1"])).ShouldBeSuccess();

        var closure = (await ReadAsync(id))!;
        closure.Should().BeEquivalentTo(new
        {
            Id = id,
            FirstDay = ClassDay,
            LastDay = ClassDay,
            Reason = "New ventilation.",
            DeclaredBy = "Ada Lovelace",
            DeclaredAt = Moments.Now,
            LiftedBy = (string?)null,
            LiftedAt = (DateTimeOffset?)null,
            InForce = true
        });
        closure.Rooms.Should().Equal("BRU-1", "BRU-2");
        var day = booked.Occurrences.Single();
        closure.AffectedClasses.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            TrainingSessionId = booked.Id.Value,
            TrainingOccurrenceId = day.Id.Value,
            TrainingTitle = "Advanced C#",
            RoomCode = "BRU-1",
            day.Schedule.StartsAt,
            day.Schedule.EndsAt
        });
        await using var context = _store.OpenSession();
        var stored = (await new TrainingSessionRepository(context).GetPublishedAsync(booked.Id))!;
        stored.Occurrences.Single().Schedule.Should().Be(day.Schedule);
        stored.Delivery.Should().Be(booked.Delivery);
    }

    /// <summary>SES-32. A class that began is no longer waiting for a decision.</summary>
    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, 0)]
    public async Task AClassThatBegan_IsNoLongerAffected(int ticks, int affected)
    {
        var booked = await BookAsync("BRU-1");
        var id = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();

        _now = booked.Occurrences.Single().Schedule.StartsAt.AddTicks(ticks);

        (await ReadAsync(id))!.AffectedClasses.Should().HaveCount(affected);
    }

    /// <summary>SES-32. A class held elsewhere counts for the room it takes, never for the usual one.</summary>
    [Fact]
    public async Task AClassHeldElsewhere_IsAffectedInTheRoomItTakes()
    {
        var booked = await BookAsync("BRU-1");
        (await MoveAsync(booked, "BRU-9")).ShouldBeSuccess();

        var usual = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();
        var taken = (await DeclareAsync(["BRU-9"])).ShouldBeSuccess();

        (await ReadAsync(usual))!.AffectedClasses.Should().BeEmpty();
        (await ReadAsync(taken))!.AffectedClasses.Should().ContainSingle().Which.RoomCode.Should().Be("BRU-9");
    }

    /// <summary>Every invalid part is reported at once, and nothing is stored.</summary>
    [Fact]
    public async Task AnInvalidClosure_IsRefusedWithEveryReason()
    {
        var result = await DeclareAsync(["BRU 1"], ClassDay, ClassDay.AddDays(-1), " ");

        result.ShouldContainError(TrainingSessionErrorCodes.InvalidRoomCode);
        result.ShouldContainError(RoomClosureErrorCodes.InvalidPeriod);
        result.ShouldContainError(RoomClosureErrorCodes.InvalidReason);
        (await DeclareAsync([])).ShouldContainError(RoomClosureErrorCodes.InvalidRooms);
        (await PageAsync(new PageRequest())).TotalCount.Should().Be(0);
    }

    /// <summary>SES-31. A class cannot move into a closed room, and can once the closure is lifted.</summary>
    [Fact]
    public async Task AClosedRoom_RefusesABookingUntilItIsReopened()
    {
        var booked = await BookAsync("BRU-1");
        var id = (await DeclareAsync(["BRU-2"])).ShouldBeSuccess();

        (await MoveAsync(booked, "BRU-2")).ShouldContainError(RoomClosureErrorCodes.RoomClosed);
        (await LiftAsync(id)).ShouldBeSuccess();
        (await MoveAsync(booked, "BRU-2")).ShouldBeSuccess();
    }

    /// <summary>SES-31. A class already in the room keeps its place while something else about it changes.</summary>
    [Fact]
    public async Task AClassAlreadyInAClosedRoom_MayStillChangeItsSeats()
    {
        var booked = await BookAsync("BRU-1");
        (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();

        (await MoveAsync(booked, "BRU-1")).ShouldBeSuccess();
    }

    /// <summary>SES-31. Closures of other rooms and other days refuse nothing.</summary>
    [Fact]
    public async Task AnotherRoomOrAnotherDay_StaysOpen()
    {
        var booked = await BookAsync("BRU-1");
        (await DeclareAsync(["BRU-3"])).ShouldBeSuccess();
        (await DeclareAsync(["BRU-2"], ClassDay.AddDays(-2), ClassDay.AddDays(-1))).ShouldBeSuccess();
        (await DeclareAsync(["BRU-2"], ClassDay.AddDays(1), ClassDay.AddDays(2))).ShouldBeSuccess();

        (await MoveAsync(booked, "BRU-2")).ShouldBeSuccess();
    }

    /// <summary>SES-33. Reopening keeps who did it, and happens once.</summary>
    [Fact]
    public async Task ALiftedClosure_KeepsItsAuthor_AndIsNotLiftedTwice()
    {
        await BookAsync("BRU-1");
        var id = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();
        _now = Moments.Now.AddHours(1);

        (await LiftAsync(Guid.NewGuid())).ShouldContainError(ErrorCodes.NotFound);
        (await LiftAsync(id)).ShouldBeSuccess();
        (await LiftAsync(id)).ShouldContainError(RoomClosureErrorCodes.AlreadyLifted);

        (await ReadAsync(id)).Should().BeEquivalentTo(new
        {
            LiftedBy = "Ada Lovelace",
            LiftedAt = (DateTimeOffset?)_now,
            InForce = false,
            AffectedClasses = Array.Empty<AffectedClassDto>()
        });
        (await ReadAsync(Guid.NewGuid())).Should().BeNull();
    }

    /// <summary>A lifting that lost a race asks the administrator to read the closure again.</summary>
    [Fact]
    public async Task ALiftingThatLostARace_IsRefused()
    {
        var id = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();
        var late = new Mock<ISchedulingUnitOfWork>();
        late.Setup(unit => unit.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException("Late.", new InvalidOperationException()));
        await using var context = _store.OpenSession();

        (await LiftAsync(Change(context, late.Object), id)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>The latest period comes first, and the eleventh closure is on the second page.</summary>
    [Fact]
    public async Task ThePage_ListsTheLatestPeriodFirst()
    {
        foreach (var days in Enumerable.Range(0, 11))
        {
            (await DeclareAsync(["BRU-1"], ClassDay.AddDays(days), ClassDay.AddDays(days))).ShouldBeSuccess();
        }

        var first = await PageAsync(new PageRequest { Page = 1, PageSize = 10 });
        var second = await PageAsync(new PageRequest { Page = 2, PageSize = 10 });

        first.TotalCount.Should().Be(11);
        first.Items.Select(closure => closure.FirstDay).Should().BeInDescendingOrder().And.StartWith(ClassDay.AddDays(10));
        second.Items.Should().ContainSingle().Which.FirstDay.Should().Be(ClassDay);
    }

    /// <summary>On one page, each closure shows the classes of its own rooms and days.</summary>
    [Fact]
    public async Task ThePage_KeepsTheClassesOfEachClosureApart()
    {
        var booked = await BookAsync("BRU-1");
        var concerned = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();
        await DeclareAsync(["BRU-1"], ClassDay.AddDays(1), ClassDay.AddDays(9));
        await DeclareAsync(["BRU-2"]);

        var page = await PageAsync(new PageRequest());

        page.Items.Should().HaveCount(3);
        page.Items.Single(closure => closure.AffectedClasses.Count > 0).Should().BeEquivalentTo(new { Id = concerned });
        page.Items.SelectMany(closure => closure.AffectedClasses).Should().ContainSingle()
            .Which.TrainingSessionId.Should().Be(booked.Id.Value);
    }

    /// <summary>NOT-51. One fact leaves per session concerned, however many of its classes are.</summary>
    [Fact]
    public async Task AClosure_StagesOneFactPerSessionConcerned()
    {
        var weekly = await StoreAsync(Sessions.PublishedOverTwoDays(InRoom("BRU-1")));
        await BookAsync("GHENT-1");
        var closure = RoomClosure.Declare(
            RoomClosureId.Generate(),
            ClosedRooms.Create([RoomCode.Create("BRU-1").ShouldBeSuccess()]).ShouldBeSuccess(),
            ClosurePeriod.Create(ClassDay, ClassDay.AddDays(30)).ShouldBeSuccess(),
            ClosureReason.Create("New ventilation.").ShouldBeSuccess(),
            Author, Moments.Now).ShouldBeSuccess();
        var staged = new List<RoomClosureAffectedSessionIntegrationEvent>();
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        publisher.Setup(outbox => outbox.PublishAsync(It.IsAny<RoomClosureAffectedSessionIntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback((IntegrationEvent fact, CancellationToken _) => staged.Add((RoomClosureAffectedSessionIntegrationEvent)fact));
        await using var context = _store.OpenSession();

        await new PublishIntegrationEventWhenRoomClosureDeclaredDomainEventHandler(publisher.Object, new RoomClosureRepository(context), new ManualClock(_now))
            .Handle(closure.DomainEvents.OfType<RoomClosureDeclaredDomainEvent>().Single(), CancellationToken.None);

        staged.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            RoomClosureId = closure.Id.Value,
            TrainingSessionId = weekly.Id.Value,
            TrainingId = weekly.TrainingId.Value,
            TrainerId = weekly.TrainerId.Value
        });
    }

    /// <summary>NOT-51. The trainer reads their classes, in their language, and never the reason.</summary>
    [Fact]
    public async Task TheTrainer_IsToldOfTheirClasses()
    {
        var booked = await BookAsync("BRU-1");
        var id = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();
        RoomClosureNotice? told = null;

        await NotifyAsync(id, booked, notice => told = notice);

        _emails.Verify(sender => sender.SendAsync(
            It.Is<EmailMessage>(message => message.Recipient == "grace@example.org"), It.IsAny<CancellationToken>()), Times.Once);
        told.Should().BeEquivalentTo(new
        {
            Title = "Advanced C#",
            TrainingSessionId = booked.Id.Value,
            FirstDay = ClassDay,
            LastDay = ClassDay,
            Classes = new[] { new ClassInClosedRoom("BRU-1", booked.Occurrences.Single().Schedule.StartsAt) }
        });
    }

    /// <summary>NOT-51. A closure lifted, or a class moved, before the email leaves silences it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATrainerWithNothingLeftToDecide_IsNotWrittenTo(bool lifted)
    {
        var booked = await BookAsync("BRU-1");
        var id = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();
        (lifted ? await LiftAsync(id) : await MoveAsync(booked, "BRU-2")).ShouldBeSuccess();

        await NotifyAsync(id, booked);

        _emails.VerifyNoOtherCalls();
    }

    /// <summary>NOT-51. A trainer whose account is gone, or a closure nobody finds, stops nothing.</summary>
    [Fact]
    public async Task WithoutAnAccountOrAClosure_NobodyIsWrittenTo()
    {
        var booked = await BookAsync("BRU-1");
        var id = (await DeclareAsync(["BRU-1"])).ShouldBeSuccess();

        await NotifyAsync(id, booked, hasAccount: false);
        await NotifyAsync(Guid.NewGuid(), booked);

        _emails.VerifyNoOtherCalls();
    }

    private async Task NotifyAsync(Guid closure, TrainingSession session, Action<RoomClosureNotice>? told = null, bool hasAccount = true)
    {
        var trainers = new Mock<ITrainerAccountQuery>();
        trainers.Setup(query => query.GetByTrainerIdAsync(session.TrainerId.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasAccount ? new TrainerAccountDto("grace@example.org", "Grace", "Hopper", "fr") : null);
        var composer = new Mock<INotificationComposer>();
        composer.Setup(letters => letters.RoomClosedForTheTrainer("fr", "Grace Hopper", It.IsAny<RoomClosureNotice>()))
            .Callback((string? _, string _, RoomClosureNotice notice) => told?.Invoke(notice))
            .Returns(new Notification("Closed", "Your classes."));
        await using var context = _store.OpenSession();
        var consumer = new NotifyTrainerWhenRoomClosureAffectedSessionIntegrationEventHandler(Query(context), trainers.Object,
            composer.Object, _emails.Object, NullLogger<NotifyTrainerWhenRoomClosureAffectedSessionIntegrationEventHandler>.Instance);

        consumer.ConsumerName.Should().Be("NotifyTrainerOfRoomClosure");
        await consumer.HandleAsync(new RoomClosureAffectedSessionIntegrationEvent(
            closure, session.Id.Value, session.TrainingId.Value, session.TrainerId.Value), CancellationToken.None);
    }

    private async Task<Result<Guid>> DeclareAsync(string[] rooms, DateOnly? first = null, DateOnly? last = null, string reason = "New ventilation.")
    {
        await using var context = _store.OpenSession();
        return await DeclareAsync(Change(context), new RoomClosureRequest(rooms, first ?? ClassDay, last ?? ClassDay, reason));
    }

    private async Task<Result> LiftAsync(Guid id)
    {
        await using var context = _store.OpenSession();
        return await LiftAsync(Change(context), id);
    }

    private async Task<RoomClosureDto?> ReadAsync(Guid id)
    {
        await using var context = _store.OpenSession();
        return await ReadAsync(Query(context), id);
    }

    private async Task<PagedResult<RoomClosureDto>> PageAsync(PageRequest paging)
    {
        await using var context = _store.OpenSession();
        return await PageAsync(Query(context), paging);
    }

    /// <summary>Close rooms through the shared change or a host's use case.</summary>
    protected virtual async Task<Result<Guid>> DeclareAsync(RoomClosureChange change, RoomClosureRequest request)
    {
        ArgumentNullException.ThrowIfNull(change);
        var id = RoomClosureId.Generate();
        var result = await change.DeclareAsync(id, request, CancellationToken.None);

        return result.Match(() => Result<Guid>.Success(id.Value), Result<Guid>.Failure);
    }

    /// <summary>Open rooms again through the shared change or a host's use case.</summary>
    protected virtual Task<Result> LiftAsync(RoomClosureChange change, Guid roomClosureId)
    {
        ArgumentNullException.ThrowIfNull(change);
        return change.LiftAsync(roomClosureId, CancellationToken.None);
    }

    /// <summary>Read one closure through the shared query or a host's use case.</summary>
    protected virtual Task<RoomClosureDto?> ReadAsync(RoomClosureQuery query, Guid roomClosureId)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.GetByIdAsync(roomClosureId, CancellationToken.None);
    }

    /// <summary>Read a page through the shared query or a host's use case.</summary>
    protected virtual Task<PagedResult<RoomClosureDto>> PageAsync(RoomClosureQuery query, PageRequest paging)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.GetPageAsync(paging, CancellationToken.None);
    }

    private RoomClosureChange Change(SchedulingDbContext context, ISchedulingUnitOfWork? unitOfWork = null) => new(
        new RoomClosureRepository(context), new TrainingSessionRepository(context), _user.Object,
        unitOfWork ?? new SchedulingUnitOfWork(context), new ManualClock(_now));

    private RoomClosureQuery Query(SchedulingDbContext context)
        => new(context, _titles.Object, _names.Object, new ManualClock(_now));

    private Task<TrainingSession> BookAsync(string room) => StoreAsync(Sessions.Published(InRoom(room)));

    private async Task<TrainingSession> StoreAsync(PlannedSession planned)
    {
        await using var context = _store.OpenSession();
        context.TrainingSessions.Add(planned.Session);
        context.TrainerCalendars.Add(planned.Calendar);
        await context.SaveChangesAsync();

        return planned.Session;
    }

    // The administration holds the only class of a session in another room, or in the same with other seats.
    private async Task<Result> MoveAsync(TrainingSession session, string room)
    {
        var day = session.Occurrences.Single();
        await using var context = _store.OpenSession();
        var change = new OccurrenceVenueChange(new TrainingSessionRepository(context), new TrainerCalendarRepository(context),
            _user.Object, new SchedulingUnitOfWork(context), new ManualClock(_now));

        return await change.ChangeAsync(new ChangeOccurrenceVenueRequest(session.Id.Value, day.Id.Value, day.Schedule.StartsAt,
            new TrainingLocationParts { RoomCode = room, Street = "Rue de la Loi 16", PostalCode = "1000", City = "Brussels" },
            7, "A smaller group."), true, CancellationToken.None);
    }

    private static DeliveryConfiguration InRoom(string room) => DeliveryConfiguration.Create(
        DeliveryMode.Onsite,
        TrainingLocation.Create(Deliveries.Location().Address, roomCode: RoomCode.Create(room).ShouldBeSuccess()).ShouldBeSuccess(),
        Deliveries.Seats(12)).ShouldBeSuccess();
}
