using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Domain;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.TrainingSessionServices;

/// <summary>
/// The use cases of <see cref="TrainingSessionApplicationService"/>, each run as a request would
/// run it and judged on what a second session reads back.
/// </summary>
public sealed class TrainingSessionApplicationServiceTests : IAsyncLifetime
{
    // Brussels is one hour ahead of UTC on that day, and it is well after Moments.Now.
    private static readonly DateOnly Day = new(2027, 3, 15);

    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>A conflicting move rolls back the entire change, including the trainer's time.</summary>
    [Fact]
    public async Task AFailedRoomMoveKeepsTheOriginalBooking()
    {
        await PublishInRoomAsync("bru-a");
        _fixture.SignInAsAnotherTrainer();
        var second = await PublishInRoomAsync("BRU-A", 12);
        var occurrence = await OnlyOccurrenceIdAsync(second.Id);
        var before = (await _fixture.ReadSessionAsync(second.Id))!.Occurrences.Single().Schedule;

        var result = await _fixture.RunAsync(service => service.RescheduleOccurrenceAsync(
            second.Id, occurrence, new TrainingOccurrenceRescheduleRequest
            {
                Day = Day,
                StartsAt = new TimeOnly(11, 0),
                EndsAt = new TimeOnly(14, 0),
                Reason = "Planned"
            }));

        result.ShouldContainError(TrainingSessionErrorCodes.RoomUnavailable);
        var stored = (await _fixture.ReadSessionAsync(second.Id))!.Occurrences.Single();
        stored.Schedule.Should().Be(before);
        stored.Reschedules.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule.Should().Be(before);
    }

    /// <summary>Moving a published session into another room requires every date to fit.</summary>
    [Fact]
    public async Task AFailedRelocationRetainsTheOriginalRoom()
    {
        await PublishInRoomAsync("A");
        _fixture.SignInAsAnotherTrainer();
        var second = await PublishInRoomAsync("B");

        var result = await _fixture.RunAsync(service => service.ChangeDeliveryAsync(second.Id,
            TrainingSessionServiceTestFixture.AHybridDelivery(roomCode: "A"), second.RowVersion));

        result.ShouldContainError(TrainingSessionErrorCodes.RoomUnavailable);
        (await _fixture.ReadBackAsync(second.Id)).Delivery!.Place!.RoomCode.Should().Be("B");
    }

    /// <summary>A postponed class no longer holds the room at its former time.</summary>
    [Fact]
    public async Task PostponementReleasesTheRoom()
    {
        var first = await PublishInRoomAsync("A");
        await _fixture.PostponeWithoutDateAsync(first.Id, await OnlyOccurrenceIdAsync(first.Id));
        _fixture.SignInAsAnotherTrainer();
        await PublishInRoomAsync("A");
    }

    /// <summary>The reserved interval follows the current published state.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingPublicationReleasesTheRoom(bool cancel)
    {
        var first = await PublishInRoomAsync("A");
        var result = await _fixture.RunAsync(service => cancel
            ? service.CancelAsync(first.Id, new TrainingSessionCancellationRequest { Cause = "VenueUnavailable" })
            : service.UnpublishAsync(first.Id));
        result.ShouldBeSuccess();

        _fixture.SignInAsAnotherTrainer();
        await PublishInRoomAsync("A");
    }

    /// <summary>After publication, all ways to add a date must respect the room reservation.</summary>
    [Fact]
    public async Task OneConflictingDatePreventsAnEntireSelection()
    {
        await PublishInRoomAsync("A");
        _fixture.SignInAsAnotherTrainer();
        var second = await PublishInRoomAsync("A", 12);
        var overlap = Request(new TimeOnly(10, 0), new TimeOnly(11, 0));
        var later = Request(new TimeOnly(16, 0), new TimeOnly(17, 0));

        (await _fixture.RunAsync(service => service.PlanOccurrenceAsync(second.Id, overlap)))
            .ShouldContainError(TrainingSessionErrorCodes.RoomUnavailable);
        (await _fixture.RunAsync(service => service.AddOccurrencesAsync(second.Id, new OccurrenceSelectionRequest([later, overlap]))))
            .ShouldContainError(TrainingSessionErrorCodes.RoomUnavailable);
        (await _fixture.ReadSessionAsync(second.Id))!.Occurrences.Should().ContainSingle();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle();
    }

    private async Task<TrainingSessionDto> PublishInRoomAsync(string code, int hour = 9)
    {
        var draft = await AReadyDraftAsync();
        if (hour != 9)
        {
            var dayId = await OnlyOccurrenceIdAsync(draft.Id);
            (await _fixture.RunAsync(service => service.ChangeOccurrenceScheduleAsync(draft.Id, dayId,
                Request(new TimeOnly(hour, 0), new TimeOnly(hour + 3, 0)), draft.RowVersion))).ShouldBeSuccess();
        }

        (await _fixture.RunAsync(service => service.ChangeDeliveryAsync(draft.Id,
            TrainingSessionServiceTestFixture.AHybridDelivery(roomCode: code), draft.RowVersion))).ShouldBeSuccess();
        (await _fixture.RunAsync(service => service.PublishAsync(draft.Id))).ShouldBeSuccess();
        return draft;
    }

    /// <summary>A trainer who has already taken a seat elsewhere cannot confirm simultaneous teaching.</summary>
    [Fact]
    public async Task PublishingDuringAnEnrollment_LeavesTheSessionInDraft()
    {
        var attended = await _fixture.APublishedSessionAsync();
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = attended.Id, Seat = "Remote" }))).ShouldBeSuccess();
        _fixture.SignInAsTheParticipatingTrainer();
        var sessionId = (await AReadyDraftAsync()).Id;

        var result = await _fixture.RunAsync(service => service.PublishAsync(sessionId));

        result.ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>A date added to a published session is held to the trainer's own seat, as publication is.</summary>
    [Fact]
    public async Task PlanOccurrence_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedSessionAsItWas()
    {
        var sessionId = (await PublishedByAnAttendingTrainerAsync()).Id;

        var result = await PlanAsync(sessionId, new TimeOnly(11, 0), new TimeOnly(12, 30));

        result.ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        await ShouldKeepItsOnlyClassAsync(sessionId);
        (await PlanAsync(sessionId, new TimeOnly(8, 0), new TimeOnly(9, 0))).ShouldBeSuccess();
    }

    /// <summary>Every date taken by the trainer's own seat is reported by its position, and none is added.</summary>
    [Fact]
    public async Task AddOccurrences_WhileTheTrainerAttendsAnotherSession_ReportsEachDateAndAddsNone()
    {
        var sessionId = (await PublishedByAnAttendingTrainerAsync()).Id;
        var free = Request(new TimeOnly(8, 0), new TimeOnly(9, 0));

        var result = await _fixture.RunAsync(service => service.AddOccurrencesAsync(sessionId, new OccurrenceSelectionRequest(
        [
            free,
            Request(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Request(new TimeOnly(10, 30), new TimeOnly(11, 30))
        ])));

        var errors = result.ShouldBeFailure();
        errors.Should().OnlyContain(error => error.ErrorCode == TrainingSessionErrorCodes.CommitmentConflict);
        errors.Select(error => error.ItemIndex).Should().Equal(1, 2);
        await ShouldKeepItsOnlyClassAsync(sessionId);
        (await _fixture.RunAsync(service => service.AddOccurrencesAsync(sessionId, new OccurrenceSelectionRequest([free]))))
            .ShouldBeSuccess();
    }

    /// <summary>A class of a published session cannot move onto the hours its trainer attends elsewhere.</summary>
    [Fact]
    public async Task ChangeOccurrenceSchedule_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedClassWhereItWas()
    {
        var session = await PublishedByAnAttendingTrainerAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);

        var result = await _fixture.RunAsync(service => service.ChangeOccurrenceScheduleAsync(
            session.Id, occurrenceId, Request(new TimeOnly(11, 0), new TimeOnly(14, 0)), session.RowVersion));

        result.ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        await ShouldKeepItsOnlyClassAsync(session.Id);
        (await _fixture.RunAsync(service => service.ChangeOccurrenceScheduleAsync(
            session.Id, occurrenceId, Request(new TimeOnly(12, 0), new TimeOnly(15, 0)), session.RowVersion)))
            .ShouldBeSuccess();
    }

    /// <summary>A draft may still be prepared on hours its trainer attends elsewhere. Publication checks them.</summary>
    [Fact]
    public async Task ADraft_MayUseTheHoursItsTrainerAttendsElsewhere()
    {
        await AttendElsewhereAsync();
        var planned = await ADraftAsync();
        var selected = await ADraftAsync();

        var occurrenceId = (await PlanAsync(planned.Id, new TimeOnly(9, 0), new TimeOnly(10, 0))).ShouldBeSuccess();
        (await _fixture.RunAsync(service => service.AddOccurrencesAsync(
            selected.Id, new OccurrenceSelectionRequest([Request(new TimeOnly(10, 0), new TimeOnly(11, 0))])))).ShouldBeSuccess();
        (await _fixture.RunAsync(service => service.ChangeOccurrenceScheduleAsync(
            planned.Id, occurrenceId, Request(new TimeOnly(11, 0), new TimeOnly(12, 0)), planned.RowVersion))).ShouldBeSuccess();
    }

    // The trainer holds a seat from nine to noon in somebody else's session.
    private async Task AttendElsewhereAsync()
    {
        var attended = await _fixture.APublishedSessionAsync();
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = attended.Id, Seat = "Remote" }))).ShouldBeSuccess();
        _fixture.SignInAsTheParticipatingTrainer();
    }

    // That trainer teaches their own published session the same day, from one to four.
    private async Task<TrainingSessionDto> PublishedByAnAttendingTrainerAsync()
    {
        await AttendElsewhereAsync();

        return await PublishInRoomAsync("own-room", hour: 13);
    }

    private async Task ShouldKeepItsOnlyClassAsync(Guid sessionId)
    {
        var schedule = (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Should().ContainSingle().Which.Schedule;
        schedule.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero));
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle().Which.Schedule.Should().Be(schedule);
    }

    /// <summary>A session starts as a draft whose trainer is the account that owns the training.</summary>
    [Fact]
    public async Task Create_ForOnesOwnTraining_StoresADraftOfThatTrainer()
    {
        var trainingId = _fixture.ATrainingOwnedBy(_fixture.Caller);

        var created = await CreatedAsync(trainingId);

        created.TrainingId.Should().Be(trainingId);
        created.Status.Should().Be(TrainingSessionStatus.Draft.Name);
        created.Occurrences.Should().BeEmpty();

        var stored = await _fixture.ReadSessionAsync(created.Id);
        stored!.TrainerId.Should().Be(_fixture.Caller);
        stored.TrainingId.Value.Should().Be(trainingId);
        stored.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// A trainer reads their sessions of a training, newest first and whatever their status; another
    /// trainer reads none of them, as if the training had none (ADR 0122).
    /// </summary>
    [Fact]
    public async Task GetByTraining_ReadsTheCallersSessions_AndNobodyElses()
    {
        var trainingId = _fixture.ATrainingOwnedBy(_fixture.Caller);
        var first = await CreatedAsync(trainingId);
        var second = await CreatedAsync(trainingId);
        await ADraftAsync();

        var page = await _fixture.RunAsync(service => service.GetByTrainingAsync(trainingId, new PageRequest()));

        page.Items.Select(session => session.Id).Should().BeEquivalentTo([second.Id, first.Id]);
        _fixture.SignInAsAnotherTrainer();
        (await _fixture.RunAsync(service => service.GetByTrainingAsync(trainingId, new PageRequest()))).Items.Should().BeEmpty();
    }

    /// <summary>
    /// A training that suggests a price starts its new session from it, and the read shows it
    /// (ADR 0125).
    /// </summary>
    [Fact]
    public async Task Create_ForATrainingThatSuggestsAPrice_StartsFromIt()
    {
        var trainingId = _fixture.ATrainingOwnedBy(_fixture.Caller);
        _fixture.SuggestsAPrice(trainingId, 450m, 21);

        var created = await CreatedAsync(trainingId);

        created.Price!.AmountExcludingVat.Should().Be(450m);
        created.Price.AmountIncludingVat.Should().Be(544.50m);
        (await _fixture.ReadSessionAsync(created.Id))!.Price!.VatRate.Should().Be(21);
    }

    /// <summary>A training that suggests no price starts a session without one.</summary>
    [Fact]
    public async Task Create_ForATrainingThatSuggestsNoPrice_StartsWithout()
    {
        var created = await CreatedAsync(_fixture.ATrainingOwnedBy(_fixture.Caller));

        created.Price.Should().BeNull();
    }

    /// <summary>A training the Catalog does not know starts no session.</summary>
    [Fact]
    public async Task Create_ForAnUnknownTraining_IsNotFound()
    {
        var result = await CreateAsync(Guid.NewGuid());

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>A training that is somebody else's answers exactly what an unknown one does.</summary>
    [Fact]
    public async Task Create_ForSomebodyElsesTraining_IsNotFound()
    {
        var trainingId = _fixture.ATrainingOwnedBy(TrainerId.Generate());

        var result = await CreateAsync(trainingId);

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// Planning writes both aggregates: the occurrence in the session, the commitment in the
    /// calendar of its trainer, opened on the way because it was the trainer's first.
    /// </summary>
    [Fact]
    public async Task PlanOccurrence_AddsTheOccurrence_AndCommitsTheTrainer()
    {
        var session = await ADraftAsync();

        var planned = await PlannedAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0));

        planned.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero),
            "nine in the morning in Brussels is eight UTC in winter");
        planned.EndsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 11, 0, 0, TimeSpan.Zero));

        var stored = await _fixture.ReadSessionAsync(session.Id);
        stored!.Occurrences.Should().ContainSingle().Which.Id.Value.Should().Be(planned.Id);

        var calendar = await _fixture.ReadCalendarAsync(_fixture.Caller);
        var commitment = calendar!.Commitments.Should().ContainSingle().Subject;
        commitment.TrainingSessionId.Value.Should().Be(session.Id);
        commitment.TrainingOccurrenceId.Value.Should().Be(planned.Id);
        commitment.Schedule.Should().Be(stored.Occurrences.Single().Schedule);
    }

    /// <summary>A second occurrence joins the calendar the first one opened.</summary>
    [Fact]
    public async Task PlanOccurrence_ASecondTime_ExtendsTheSameCalendar()
    {
        var session = await ADraftAsync();
        (await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        (await PlanAsync(session.Id, new TimeOnly(13, 0), new TimeOnly(16, 0))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Should().HaveCount(2);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().HaveCount(2);
    }

    /// <summary>
    /// The rule one session cannot see: the trainer is taken by another of their sessions, so
    /// the calendar refuses and neither aggregate is written.
    /// </summary>
    [Fact]
    public async Task PlanOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsRefusedAndWritesNothing()
    {
        var first = await ADraftAsync();
        var second = await ADraftAsync();
        (await PlanAsync(first.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        var result = await PlanAsync(second.Id, new TimeOnly(11, 0), new TimeOnly(14, 0));

        result.ShouldContainError(TrainerCalendarErrorCodes.Overlap);
        (await _fixture.ReadSessionAsync(second.Id))!.Occurrences.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle();
    }

    /// <summary>The session's own rule still speaks first: two of its occurrences cannot overlap.</summary>
    [Fact]
    public async Task PlanOccurrence_OverlappingAnotherOfTheSameSession_IsRefusedByTheSession()
    {
        var session = await ADraftAsync();
        (await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        var result = await PlanAsync(session.Id, new TimeOnly(11, 0), new TimeOnly(14, 0));

        result.ShouldContainError(TrainingSessionErrorCodes.OccurrencesOverlap);
    }

    /// <summary>The clock handed to the domain is the one the use case read: the past is refused.</summary>
    [Fact]
    public async Task PlanOccurrence_InThePast_IsRefused()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.PlanOccurrenceAsync(
            session.Id,
            new TrainingOccurrencePlanningRequest
            {
                Day = DateOnly.FromDateTime(Moments.Now.UtcDateTime).AddDays(-1),
                StartsAt = new TimeOnly(9, 0),
                EndsAt = new TimeOnly(12, 0)
            }));

        result.ShouldContainError(TrainingSessionErrorCodes.OccurrenceInThePast);
    }

    /// <summary>A time the clocks skip in Brussels is the domain's refusal, passed through.</summary>
    [Fact]
    public async Task PlanOccurrence_AtATimeThatDoesNotExistInBrussels_IsRefused()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.PlanOccurrenceAsync(
            session.Id,
            new TrainingOccurrencePlanningRequest
            {
                Day = new DateOnly(2027, 3, 28),
                StartsAt = new TimeOnly(2, 30),
                EndsAt = new TimeOnly(5, 0)
            }));

        result.ShouldContainError(TrainingSessionErrorCodes.LocalTimeDoesNotExist);
    }

    /// <summary>A session that is somebody else's is not found, and stays untouched.</summary>
    [Fact]
    public async Task PlanOccurrence_InSomebodyElsesSession_IsNotFound()
    {
        var session = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0));

        result.ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Should().BeEmpty();
    }

    /// <summary>A save that lost a race on either version is a conflict, not an exception.</summary>
    [Fact]
    public async Task PlanOccurrence_WhenTheSaveLosesARace_IsAConcurrencyConflict()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(
            service => service.PlanOccurrenceAsync(session.Id, Request(new TimeOnly(9, 0), new TimeOnly(12, 0))),
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>Two requests opening the same trainer's first calendar: the loser is a conflict too.</summary>
    [Fact]
    public async Task PlanOccurrence_WhenTheCalendarWasOpenedMeanwhile_IsAConcurrencyConflict()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(
            service => service.PlanOccurrenceAsync(session.Id, Request(new TimeOnly(9, 0), new TimeOnly(12, 0))),
            saveFails: new UniqueConstraintViolationException("Taken.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>A session is read with its occurrences in the order they take place.</summary>
    [Fact]
    public async Task GetById_AnswersTheSessionWithItsOccurrencesInOrder()
    {
        var session = await ADraftAsync();
        var afternoon = await PlannedAsync(session.Id, new TimeOnly(13, 0), new TimeOnly(16, 0));
        var morning = await PlannedAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0));

        var read = (await _fixture.RunAsync(service => service.GetByIdAsync(session.Id))).ShouldBeSuccess();

        read.Id.Should().Be(session.Id);
        read.Occurrences.Select(occurrence => occurrence.Id).Should().Equal(morning.Id, afternoon.Id);
    }

    /// <summary>A session that is somebody else's is not found rather than refused.</summary>
    [Fact]
    public async Task GetById_OfSomebodyElsesSession_IsNotFound()
    {
        var session = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.RunAsync(service => service.GetByIdAsync(session.Id));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// A hybrid delivery is stored with both of its sides, and the session read back from the
    /// use case says so.
    /// </summary>
    [Fact]
    public async Task ChangeDelivery_ToAHybridOne_StoresBothSides()
    {
        var session = await ADraftAsync();

        (await _fixture.RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, AHybridDelivery(), session.RowVersion))).ShouldBeSuccess();
        var described = await _fixture.ReadBackAsync(session.Id);

        described.Delivery!.Mode.Should().Be(DeliveryMode.Hybrid.Name);
        described.Delivery.Place!.City.Should().Be("Brussels");
        described.Delivery.RemoteRoom!.Url.Should().Be("https://meet.example.com/session");
        described.Delivery.OnsiteCapacity.Should().Be(12);

        var stored = (await _fixture.ReadSessionAsync(session.Id))!.Delivery!;
        stored.Mode.Should().Be(DeliveryMode.Hybrid);
        stored.Location!.Address.Street.Should().Be("Rue de la Loi 16");
        stored.RemoteAccess!.Url.Should().Be(new Uri("https://meet.example.com/session"));
    }

    /// <summary>A mode the domain does not spell is refused by name, and nothing is written.</summary>
    [Fact]
    public async Task ChangeDelivery_InAModeNobodyKnows_IsRefusedAndWritesNothing()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, new TrainingSessionDeliveryRequest
            {
                Mode = "Online",
                RemoteRoom = new RemoteAccessParts { Url = "https://meet.example.com/session" }
            },
            session.RowVersion));

        result.ShouldContainError(TrainingSessionErrorCodes.UnknownDeliveryMode);
        (await _fixture.ReadSessionAsync(session.Id))!.Delivery.Should().BeNull();
    }

    /// <summary>An onsite delivery sent without its place is the domain's refusal, passed through.</summary>
    [Fact]
    public async Task ChangeDelivery_OnsiteWithoutAPlace_IsRefused()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, new TrainingSessionDeliveryRequest { Mode = DeliveryMode.Onsite.Name, OnsiteCapacity = 12 },
            session.RowVersion));

        result.ShouldContainError(TrainingSessionErrorCodes.InvalidDelivery);
    }

    /// <summary>A version the caller did not read is a conflict, and nothing is written.</summary>
    [Fact]
    public async Task ChangeDelivery_OnAVersionThatIsNotTheStoredOne_IsAConcurrencyConflict()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, AHybridDelivery(), [1, 2, 3, 4, 5, 6, 7, 8]));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadSessionAsync(session.Id))!.Delivery.Should().BeNull();
    }

    /// <summary>A session that is somebody else's is not found, whatever version is sent.</summary>
    [Fact]
    public async Task ChangeDelivery_OfSomebodyElsesSession_IsNotFound()
    {
        var session = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, AHybridDelivery(), session.RowVersion));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>A save that lost a race is a conflict, not an exception.</summary>
    [Fact]
    public async Task ChangeDelivery_WhenTheSaveLosesARace_IsAConcurrencyConflict()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(
            service => service.ChangeDeliveryAsync(session.Id, AHybridDelivery(), session.RowVersion),
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>The enrollment period is entered in Brussels time and stored as two instants.</summary>
    [Fact]
    public async Task ChangeEnrollmentPeriod_ReadsBothEndsInBrusselsTime()
    {
        var session = await ADraftAsync();

        (await _fixture.RunAsync(service => service.ChangeEnrollmentPeriodAsync(
            session.Id,
            new TrainingSessionEnrollmentPeriodRequest
            {
                OpensOn = new DateOnly(2027, 2, 1),
                OpensAt = new TimeOnly(9, 0),
                ClosesOn = new DateOnly(2027, 3, 10),
                ClosesAt = new TimeOnly(18, 0)
            },
            session.RowVersion))).ShouldBeSuccess();
        var described = await _fixture.ReadBackAsync(session.Id);

        described.EnrollmentOpensAt.Should().Be(new DateTimeOffset(2027, 2, 1, 8, 0, 0, TimeSpan.Zero),
            "nine in the morning in Brussels is eight UTC in winter");
        described.EnrollmentClosesAt.Should().Be(new DateTimeOffset(2027, 3, 10, 17, 0, 0, TimeSpan.Zero));

        var stored = (await _fixture.ReadSessionAsync(session.Id))!.EnrollmentPeriod!;
        stored.OpensAt.Should().Be(described.EnrollmentOpensAt);
        stored.ClosesAt.Should().Be(described.EnrollmentClosesAt);
    }

    /// <summary>An enrollment that closes before it opens is refused, and nothing is written.</summary>
    [Fact]
    public async Task ChangeEnrollmentPeriod_ClosingBeforeItOpens_IsRefusedAndWritesNothing()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.ChangeEnrollmentPeriodAsync(
            session.Id,
            new TrainingSessionEnrollmentPeriodRequest
            {
                OpensOn = new DateOnly(2027, 3, 10),
                OpensAt = new TimeOnly(9, 0),
                ClosesOn = new DateOnly(2027, 2, 1),
                ClosesAt = new TimeOnly(18, 0)
            },
            session.RowVersion));

        result.ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesBeforeItOpens);
        (await _fixture.ReadSessionAsync(session.Id))!.EnrollmentPeriod.Should().BeNull();
    }

    /// <summary>
    /// A published session's enrollment cannot be made to close before now: the use case judges it
    /// at the instant it read, and nothing is written.
    /// </summary>
    [Fact]
    public async Task ChangeEnrollmentPeriod_OfAPublishedSession_ClosingBeforeNow_IsRefusedAndWritesNothing()
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();
        var before = (await _fixture.ReadSessionAsync(session.Id))!.EnrollmentPeriod;

        var result = await _fixture.RunAsync(service => service.ChangeEnrollmentPeriodAsync(
            session.Id,
            new TrainingSessionEnrollmentPeriodRequest
            {
                OpensOn = new DateOnly(2027, 2, 1),
                OpensAt = new TimeOnly(9, 0),
                ClosesOn = new DateOnly(2027, 2, 20),
                ClosesAt = new TimeOnly(18, 0)
            },
            session.RowVersion));

        result.ShouldContainError(TrainingSessionErrorCodes.EnrollmentAlreadyClosed);
        (await _fixture.ReadSessionAsync(session.Id))!.EnrollmentPeriod.Should().Be(before);
    }

    /// <summary>The minimum is stored and read back.</summary>
    [Fact]
    public async Task ChangeMinimumParticipants_StoresTheThreshold()
    {
        var session = await ADraftAsync();

        (await _fixture.RunAsync(service => service.ChangeMinimumParticipantsAsync(
            session.Id, 6, session.RowVersion))).ShouldBeSuccess();
        var described = await _fixture.ReadBackAsync(session.Id);

        described.MinimumParticipants.Should().Be(6);
        (await _fixture.ReadSessionAsync(session.Id))!.MinimumParticipants!.Count.Should().Be(6);
    }

    /// <summary>
    /// A minimum above the seats of a session held in a room alone is the domain's refusal, passed
    /// through.
    /// </summary>
    [Fact]
    public async Task ChangeMinimumParticipants_AboveTheSeatsOffered_IsRefused()
    {
        var session = await ADraftAsync();
        var inTheRoomAlone = new TrainingSessionDeliveryRequest
        {
            Mode = DeliveryMode.Onsite.Name,
            Place = AHybridDelivery().Place,
            OnsiteCapacity = 12
        };
        (await _fixture.RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, inTheRoomAlone, session.RowVersion))).ShouldBeSuccess();
        var delivered = await _fixture.ReadBackAsync(session.Id);

        var result = await _fixture.RunAsync(service => service.ChangeMinimumParticipantsAsync(
            session.Id, 13, delivered.RowVersion));

        result.ShouldContainError(TrainingSessionErrorCodes.MinimumAboveCapacity);
    }

    /// <summary>A version the caller did not read is a conflict for the minimum too.</summary>
    [Fact]
    public async Task ChangeMinimumParticipants_OnAVersionThatIsNotTheStoredOne_IsAConcurrencyConflict()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.ChangeMinimumParticipantsAsync(
            session.Id, 6, [1, 2, 3, 4, 5, 6, 7, 8]));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadSessionAsync(session.Id))!.MinimumParticipants.Should().BeNull();
    }

    /// <summary>A session read back carries its whole description.</summary>
    [Fact]
    public async Task GetById_AnswersTheDescription()
    {
        var session = await ADraftAsync();
        (await _fixture.RunAsync(service => service.ChangeDeliveryAsync(
            session.Id, AHybridDelivery(), session.RowVersion))).ShouldBeSuccess();
        (await _fixture.RunAsync(service => service.ChangeMinimumParticipantsAsync(
            session.Id, 6, session.RowVersion))).ShouldBeSuccess();

        var read = (await _fixture.RunAsync(service => service.GetByIdAsync(session.Id))).ShouldBeSuccess();

        read.Delivery!.Mode.Should().Be(DeliveryMode.Hybrid.Name);
        read.MinimumParticipants.Should().Be(6);
        read.EnrollmentOpensAt.Should().BeNull("no enrollment period was set");
    }

    /// <summary>
    /// A draft that says everything publication asks for, of a training on offer, is published.
    /// </summary>
    [Fact]
    public async Task Publish_AReadyDraft_PublishesIt()
    {
        var session = await AReadyDraftAsync();

        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// A draft whose training the Catalog no longer offers is refused by the session, and stays a
    /// draft.
    /// </summary>
    [Fact]
    public async Task Publish_WhenTheTrainingIsNotOnOffer_IsRefusedAndWritesNothing()
    {
        var session = await AReadyDraftAsync();
        _fixture.TrainingsAreOnOffer = false;

        var result = await _fixture.RunAsync(service => service.PublishAsync(session.Id));

        result.ShouldContainError(TrainingSessionErrorCodes.TrainingNotOnOffer);
        (await _fixture.ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>An empty draft hears of everything it lacks at once, the minimum included.</summary>
    [Fact]
    public async Task Publish_AnEmptyDraft_ReportsEverythingItLacks()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.PublishAsync(session.Id));

        result.ShouldBeFailure().Select(error => error.ErrorCode).Should().BeEquivalentTo(
        [
            TrainingSessionErrorCodes.NoOccurrence,
            TrainingSessionErrorCodes.NoDelivery,
            TrainingSessionErrorCodes.NoEnrollmentPeriod,
            TrainingSessionErrorCodes.NoMinimumParticipants,
            TrainingSessionErrorCodes.NoPrice,
        ]);
    }

    /// <summary>A session already published is refused by name.</summary>
    [Fact]
    public async Task Publish_ASessionAlreadyPublished_IsRefused()
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        var result = await _fixture.RunAsync(service => service.PublishAsync(session.Id));

        result.ShouldContainError(TrainingSessionErrorCodes.NotDraft);
    }

    /// <summary>A session that is somebody else's is not found, and stays a draft.</summary>
    [Fact]
    public async Task Publish_SomebodyElsesSession_IsNotFound()
    {
        var session = await AReadyDraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.RunAsync(service => service.PublishAsync(session.Id));

        result.ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>A publication whose save lost a race is a conflict, not an exception.</summary>
    [Fact]
    public async Task Publish_WhenTheSaveLosesARace_IsAConcurrencyConflict()
    {
        var session = await AReadyDraftAsync();

        var result = await _fixture.RunAsync(
            service => service.PublishAsync(session.Id),
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>
    /// A published session nobody enrolled in goes back to a draft, and its trainer's calendar
    /// still holds its hours.
    /// </summary>
    [Fact]
    public async Task Unpublish_APublishedSession_TakesItBackToADraftThatKeepsItsSlot()
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.RunAsync(service => service.UnpublishAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Draft);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle();
    }

    /// <summary>SES-35. Once a colleague declined, a return to draft or a new time is stored with the class given back.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeclinedReplacement_IsForgottenByAReturnToDraftOrANewTime(bool toDraft)
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);
        await _fixture.DeclineCoverAsync(session.Id, occurrenceId);
        var read = await _fixture.ReadBackAsync(session.Id);
        read.Occurrences.Single().AssignedToOwner.Should().BeFalse();

        (await _fixture.RunAsync(service => toDraft
            ? service.UnpublishAsync(session.Id)
            : service.ChangeOccurrenceScheduleAsync(
                session.Id, occurrenceId, Request(new TimeOnly(13, 0), new TimeOnly(16, 0)), read.RowVersion))).ShouldBeSuccess();

        var stored = (await _fixture.ReadSessionAsync(session.Id))!;
        stored.Status.Should().Be(toDraft ? TrainingSessionStatus.Draft : TrainingSessionStatus.Published);
        stored.Occurrences.Single().NeedsReplacement.Should().BeFalse();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule
            .Should().Be(stored.Occurrences.Single().Schedule);
    }

    /// <summary>
    /// SES-35. Alone or in the list, the session reads as held while a colleague teaches its class, and as free
    /// once a colleague declined.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASession_ReadsWhetherAReplacementHoldsIt_AloneAndInTheList(bool held)
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);
        (await _fixture.ReadBackAsync(session.Id)).HeldByAReplacement.Should().BeFalse("nobody was asked");
        await (held
            ? _fixture.LeaveCoverUnansweredAsync(session.Id, occurrenceId, TrainerId.Generate())
            : _fixture.DeclineCoverAsync(session.Id, occurrenceId));

        (await _fixture.ReadBackAsync(session.Id)).HeldByAReplacement.Should().Be(held);
        (await _fixture.RunAsync(service => service.GetByTrainingAsync(session.TrainingId, new PageRequest())))
            .Items.Should().ContainSingle().Which.HeldByAReplacement.Should().Be(held);
    }

    /// <summary>A draft is not unpublished: it is refused by name.</summary>
    [Fact]
    public async Task Unpublish_ADraft_IsRefused()
    {
        var session = await AReadyDraftAsync();

        var result = await _fixture.RunAsync(service => service.UnpublishAsync(session.Id));

        result.ShouldContainError(TrainingSessionErrorCodes.NotPublished);
    }

    /// <summary>A session that is somebody else's is not found to unpublish.</summary>
    [Fact]
    public async Task Unpublish_SomebodyElsesSession_IsNotFound()
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.RunAsync(service => service.UnpublishAsync(session.Id));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// A published session is canceled for the trainer's cause: the session keeps why, when and
    /// which account, its note included, gives its hours back, and reads its cancellation.
    /// </summary>
    [Fact]
    public async Task Cancel_APublishedSession_RecordsWhy_AndGivesItsHoursBack()
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.RunAsync(service => service.CancelAsync(
            session.Id,
            new TrainingSessionCancellationRequest { Cause = "VenueUnavailable", Note = "The room flooded." })))
            .ShouldBeSuccess();

        var stored = (await _fixture.ReadSessionAsync(session.Id))!;
        stored.Status.Should().Be(TrainingSessionStatus.Canceled);
        stored.Cancellation!.Cause.Should().Be(CancellationCause.VenueUnavailable);
        stored.Cancellation.CanceledAt.Should().Be(Moments.Now);
        stored.Cancellation.CanceledBy.Should().Be(_fixture.CallerAccount, "the account acted, as the session's trainer");
        stored.Cancellation.Note!.Value.Should().Be("The room flooded.");
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().BeEmpty();

        var read = (await _fixture.RunAsync(service => service.GetByIdAsync(session.Id))).ShouldBeSuccess();
        read.Cancellation!.Cause.Should().Be("VenueUnavailable");
        read.Cancellation.ByTheSystem.Should().BeFalse();
        read.Cancellation.Note.Should().Be("The room flooded.");
    }

    /// <summary>
    /// A cause the trainer may not name and a blank note are both reported, and nothing is written.
    /// </summary>
    [Fact]
    public async Task Cancel_AnUnknownCauseAndABlankNote_ReportsBoth_AndWritesNothing()
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        var result = await _fixture.RunAsync(service => service.CancelAsync(
            session.Id, new TrainingSessionCancellationRequest { Cause = "BelowMinimum", Note = "  " }));

        var errors = result.ShouldBeFailure();
        errors.Select(error => error.ErrorCode).Should().BeEquivalentTo(
            [TrainingSessionErrorCodes.UnknownCancellationCause, TrainingSessionErrorCodes.InvalidCancellationNote]);
        (await _fixture.ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// A draft is discarded: it is gone, and so are the hours it held.
    /// </summary>
    [Fact]
    public async Task Discard_ADraft_DeletesIt_AndGivesItsHoursBack()
    {
        var session = await AReadyDraftAsync();

        (await _fixture.RunAsync(service => service.DiscardAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(session.Id)).Should().BeNull();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// A published session is not discarded, and somebody else's is not found.
    /// </summary>
    [Fact]
    public async Task Discard_APublishedSession_IsRefused_AndSomebodyElsesIsNotFound()
    {
        var session = await AReadyDraftAsync();
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.RunAsync(service => service.DiscardAsync(session.Id)))
            .ShouldContainError(TrainingSessionErrorCodes.NotDraft);

        _fixture.SignInAsAnotherTrainer();
        (await _fixture.RunAsync(service => service.DiscardAsync(session.Id)))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// An occurrence of a draft moves by an ordinary edit, in the session and the calendar, and
    /// leaves no trace; the session answers its new state.
    /// </summary>
    [Fact]
    public async Task ChangeOccurrenceSchedule_OfADraft_MovesItInTheSessionAndTheCalendar()
    {
        var session = await AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);

        (await _fixture.RunAsync(service => service.ChangeOccurrenceScheduleAsync(
            session.Id,
            occurrenceId,
            new TrainingOccurrencePlanningRequest { Day = Day, StartsAt = new TimeOnly(13, 0), EndsAt = new TimeOnly(16, 0) },
            session.RowVersion))).ShouldBeSuccess();
        var changed = await _fixture.ReadBackAsync(session.Id);

        var occurrence = changed.Occurrences.Should().ContainSingle().Subject;
        occurrence.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero));
        occurrence.Reschedules.Should().BeEmpty("an ordinary edit leaves no trace");
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule.StartsAt
            .Should().Be(occurrence.StartsAt);
    }

    /// <summary>
    /// A move on a version the caller did not read is a conflict, and nothing moves.
    /// </summary>
    [Fact]
    public async Task ChangeOccurrenceSchedule_OnAVersionThatIsNotTheStoredOne_IsAConflict()
    {
        var session = await AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);

        var result = await _fixture.RunAsync(service => service.ChangeOccurrenceScheduleAsync(
            session.Id,
            occurrenceId,
            new TrainingOccurrencePlanningRequest { Day = Day, StartsAt = new TimeOnly(13, 0), EndsAt = new TimeOnly(16, 0) },
            [1, 2, 3, 4, 5, 6, 7, 8]));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Single().Schedule.StartsAt
            .Should().Be(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero));
    }

    /// <summary>
    /// An occurrence of a draft is removed and gives its hours back; the last one of a published
    /// session stays.
    /// </summary>
    [Fact]
    public async Task RemoveOccurrence_FreesItsHours_ButNotTheLastOfAPublishedSession()
    {
        var session = await AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.RunAsync(service => service.RemoveOccurrenceAsync(session.Id, occurrenceId, session.RowVersion)))
            .ShouldContainError(TrainingSessionErrorCodes.NoOccurrence);

        (await _fixture.RunAsync(service => service.UnpublishAsync(session.Id))).ShouldBeSuccess();
        (await _fixture.RunAsync(service => service.RemoveOccurrenceAsync(
            session.Id, occurrenceId, session.RowVersion))).ShouldBeSuccess();
        var removed = await _fixture.ReadBackAsync(session.Id);

        removed.Occurrences.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// An occurrence of a published session that has begun is neither moved nor removed by an
    /// ordinary edit, and the refusal saves nothing.
    /// </summary>
    [Fact]
    public async Task ChangeAndRemoveOccurrence_OnceItHasBegun_AreRefusedWithoutSaving()
    {
        var session = await AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();
        var before = (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Single().Schedule;
        _fixture.Now = before.StartsAt;

        (await _fixture.RunAsync(service => service.ChangeOccurrenceScheduleAsync(
            session.Id,
            occurrenceId,
            new TrainingOccurrencePlanningRequest
            {
                Day = Day.AddDays(7),
                StartsAt = new TimeOnly(9, 0),
                EndsAt = new TimeOnly(12, 0)
            },
            session.RowVersion))).ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);
        (await _fixture.RunAsync(service => service.RemoveOccurrenceAsync(session.Id, occurrenceId, session.RowVersion)))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);

        (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Single().Schedule.Should().Be(before);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule.Should().Be(before);
    }

    /// <summary>
    /// An occurrence of a published session is rescheduled: it moves, and its history keeps the
    /// previous hours, the reason, the instant, the caller's account and the note.
    /// </summary>
    [Fact]
    public async Task RescheduleOccurrence_MovesIt_AndKeepsTheTrace()
    {
        var session = await AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        (await _fixture.RunAsync(service => service.RescheduleOccurrenceAsync(
            session.Id,
            occurrenceId,
            new TrainingOccurrenceRescheduleRequest
            {
                Day = Day,
                StartsAt = new TimeOnly(13, 0),
                EndsAt = new TimeOnly(16, 0),
                Reason = "Planned",
                Note = "The room is taken in the morning."
            }))).ShouldBeSuccess();

        var reschedule = (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Single().Reschedules.Single();
        reschedule.Reason.Should().Be(RescheduleReason.Planned);
        reschedule.RescheduledBy.Should().Be(_fixture.CallerAccount, "the account acted, as the session's trainer");
        reschedule.RescheduledAt.Should().Be(Moments.Now);
        reschedule.Note!.Value.Should().Be("The room is taken in the morning.");
        reschedule.PreviousSchedule.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero));
        reschedule.NewSchedule.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero));

        var read = (await _fixture.RunAsync(service => service.GetByIdAsync(session.Id))).ShouldBeSuccess();
        read.Occurrences.Single().Reschedules.Single().Note.Should().Be("The room is taken in the morning.");
    }

    /// <summary>
    /// An unknown reason and a blank note are both reported, and nothing moves.
    /// </summary>
    [Fact]
    public async Task RescheduleOccurrence_AnUnknownReasonAndABlankNote_ReportsBoth()
    {
        var session = await AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(session.Id);
        (await _fixture.RunAsync(service => service.PublishAsync(session.Id))).ShouldBeSuccess();

        var result = await _fixture.RunAsync(service => service.RescheduleOccurrenceAsync(
            session.Id,
            occurrenceId,
            new TrainingOccurrenceRescheduleRequest
            {
                Day = Day,
                StartsAt = new TimeOnly(13, 0),
                EndsAt = new TimeOnly(16, 0),
                Reason = "Illness",
                Note = " "
            }));

        result.ShouldBeFailure().Select(error => error.ErrorCode).Should().BeEquivalentTo(
            [TrainingSessionErrorCodes.UnknownRescheduleReason, TrainingSessionErrorCodes.InvalidRescheduleNote]);
        (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Single().Reschedules.Should().BeEmpty();
    }

    /// <summary>Preview is a read. A conflict on the last row leaves the first free to be confirmed after correction.</summary>
    [Fact]
    public async Task RepeatedOccurrences_RecheckThePreviewBeforeSaving()
    {
        var id = (await ADraftAsync()).Id;
        var other = (await ADraftAsync()).Id;
        var request = new OccurrencePreviewRequest(Day, new TimeOnly(21, 0), TimeOnly.MinValue, 2, "Weekly");
        var first = new TrainingOccurrencePlanningRequest { Day = Day, StartsAt = request.StartsAt, EndsAt = request.EndsAt };
        var last = new TrainingOccurrencePlanningRequest { Day = Day.AddDays(7), StartsAt = request.StartsAt, EndsAt = request.EndsAt };

        var preview = await _fixture.RunAsync(service => service.GetOccurrencePreviewAsync(id, request));
        preview!.Occurrences.Select(item => item.Occupied).Should().Equal(false, false);
        (await _fixture.ReadCalendarAsync(_fixture.Caller)).Should().BeNull();

        (await _fixture.RunAsync(service => service.AddOccurrencesAsync(other, new([last])))).ShouldBeSuccess();
        var result = await _fixture.RunAsync(service => service.AddOccurrencesAsync(id, new([first, last])));
        result.ShouldContainError(TrainerCalendarErrorCodes.Overlap);
        result.ShouldBeFailure().Single().ItemIndex.Should().Be(1);
        (await _fixture.ReadSessionAsync(id))!.Occurrences.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle();
        var updated = await _fixture.RunAsync(service => service.GetOccurrencePreviewAsync(id, request));
        updated!.Occurrences.Select(item => item.Occupied).Should().Equal(false, true);

        var correction = new TrainingOccurrencePlanningRequest
        {
            Day = last.Day,
            StartsAt = new TimeOnly(20, 0),
            EndsAt = last.StartsAt
        };
        (await _fixture.RunAsync(service => service.AddOccurrencesAsync(id, new([first, correction])))).ShouldBeSuccess();
        (await _fixture.ReadSessionAsync(id))!.Occurrences.Should().HaveCount(2);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().HaveCount(3);
    }

    /// <summary>Another trainer can neither preview nor confirm a selection for this session.</summary>
    [Fact]
    public async Task RepeatedOccurrences_HideSomebodyElsesSession()
    {
        var id = (await ADraftAsync()).Id;
        _fixture.SignInAsAnotherTrainer();
        var request = new OccurrencePreviewRequest(Day, new TimeOnly(21, 0), TimeOnly.MinValue, 1, "Weekly");
        var first = new TrainingOccurrencePlanningRequest { Day = Day, StartsAt = request.StartsAt, EndsAt = request.EndsAt };

        (await _fixture.RunAsync(service => service.GetOccurrencePreviewAsync(id, request))).Should().BeNull();
        (await _fixture.RunAsync(service => service.AddOccurrencesAsync(id, new([first])))).ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(id))!.Occurrences.Should().BeEmpty();
    }

    /// <summary>Concurrent first reservations map to one conflict for the whole selection.</summary>
    [Fact]
    public async Task RepeatedOccurrences_AConcurrentFirstCalendarIsAConflict()
    {
        var id = (await ADraftAsync()).Id;
        var first = new TrainingOccurrencePlanningRequest { Day = Day, StartsAt = new TimeOnly(21, 0), EndsAt = TimeOnly.MinValue };
        var last = new TrainingOccurrencePlanningRequest { Day = Day.AddDays(7), StartsAt = first.StartsAt, EndsAt = first.EndsAt };
        var collision = new UniqueConstraintViolationException("Taken.", new InvalidOperationException());

        var result = await _fixture.RunAsync(service => service.AddOccurrencesAsync(id, new([first, last])), saveFails: collision);

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadSessionAsync(id))!.Occurrences.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller)).Should().BeNull();
    }

    private async Task<Guid> OnlyOccurrenceIdAsync(Guid sessionId)
        => (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single().Id.Value;

    private async Task<TrainingSessionDto> ADraftAsync()
        => await CreatedAsync(_fixture.ATrainingOwnedBy(_fixture.Caller));

    private Task<Shared.Common.Results.Result<Guid>> CreateAsync(Guid trainingId)
        => _fixture.RunAsync(service => service.CreateAsync(new TrainingSessionCreationRequest { TrainingId = trainingId }));

    // Creates a draft, then reads it back by the identifier the creation answered: a creation
    // answers the identity of what it created and nothing more (ADR 0129).
    private async Task<TrainingSessionDto> CreatedAsync(Guid trainingId)
        => await _fixture.ReadBackAsync((await CreateAsync(trainingId)).ShouldBeSuccess());

    private Task<Shared.Common.Results.Result<Guid>> PlanAsync(Guid sessionId, TimeOnly startsAt, TimeOnly endsAt)
        => _fixture.RunAsync(service => service.PlanOccurrenceAsync(sessionId, Request(startsAt, endsAt)));

    // Plans an occurrence, then reads it back with its session by the identifier the planning answered.
    private async Task<TrainingOccurrenceDto> PlannedAsync(Guid sessionId, TimeOnly startsAt, TimeOnly endsAt)
    {
        var occurrenceId = (await PlanAsync(sessionId, startsAt, endsAt)).ShouldBeSuccess();

        return (await _fixture.ReadBackAsync(sessionId)).Occurrences.Single(occurrence => occurrence.Id == occurrenceId);
    }

    private static TrainingOccurrencePlanningRequest Request(TimeOnly startsAt, TimeOnly endsAt)
        => new() { Day = Day, StartsAt = startsAt, EndsAt = endsAt };

    private Task<TrainingSessionDto> AReadyDraftAsync() => _fixture.AReadyDraftAsync();

    private static TrainingSessionDeliveryRequest AHybridDelivery() => TrainingSessionServiceTestFixture.AHybridDelivery();
}
