using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// A training session written through its repository and read back through another session.
/// </summary>
/// <remarks>
/// What is asserted is always what a second session reads: the mapping is the thing under test,
/// and an aggregate the test still holds would say nothing about it.
/// </remarks>
public sealed class TrainingSessionRepositoryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>A venue saved before room codes existed remains unmanaged until a trainer assigns a code.</summary>
    [Fact]
    public async Task APreviousDeliveryWithoutARoomCodeStillReads()
    {
        var (session, _) = Sessions.Published();
        await AddAsync(session);
        const string earlier = """
            {"Mode":"Onsite","Location":{"Street":"Rue de la Loi 16","PostalCode":"1000","City":"Brussels",
            "VenueName":null,"Instructions":null},"OnsiteCapacity":10,"RemoteAccess":null}
            """;
        await _store.ExecuteAsync($"""UPDATE "TrainingSession" SET "Delivery" = {earlier}""");

        (await ReadAsync(session.Id)).Delivery.Should().Be(Deliveries.Onsite());
    }

    /// <summary>A draft that has said nothing yet comes back saying nothing.</summary>
    [Fact]
    public async Task ABareDraft_ComesBackWithNothingSaid()
    {
        var (draft, _) = Sessions.Draft();
        await AddAsync(draft);

        var stored = await ReadAsync(draft.Id);

        stored.TrainingId.Should().Be(draft.TrainingId);
        stored.TrainerId.Should().Be(draft.TrainerId);
        stored.Status.Should().Be(TrainingSessionStatus.Draft);
        stored.Delivery.Should().BeNull("a draft that has not said how it is delivered has a null column");
        stored.EnrollmentPeriod.Should().BeNull();
        stored.MinimumParticipants.Should().BeNull();
        stored.Occupancy.Should().Be(SeatOccupancy.Empty);
        stored.HasEverHadAnEnrollment.Should().BeFalse();
        stored.Occurrences.Should().BeEmpty();
    }

    /// <summary>An empty session retains the enrollment history stored under the original column name.</summary>
    [Fact]
    public async Task TheExistingEnrollmentColumn_KeepsAnEmptySessionPublished()
    {
        var (session, _) = Sessions.Published();
        await AddAsync(session);
        await _store.ExecuteAsync($"""UPDATE "TrainingSession" SET "EnrollmentHasBegun" = {true}""");

        var stored = await ReadAsync(session.Id);

        stored.HasEverHadAnEnrollment.Should().BeTrue();
        stored.Occupancy.Should().Be(SeatOccupancy.Empty);
        stored.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.EnrollmentHasBegun);
    }

    /// <summary>Every part of a session with an enrollment survives the round trip.</summary>
    [Fact]
    public async Task ASessionWithAnEnrollment_ComesBackAsItWasWritten()
    {
        var delivery = DeliveryConfiguration.Create(
            DeliveryMode.Hybrid,
            TrainingLocation.Create(
                PostalAddress.Create("Rue de la Loi 16", "1000", "Brussels").ShouldBeSuccess(),
                VenueName.Create("The Egg").ShouldBeSuccess(),
                AccessInstructions.Create("Second floor, ring twice.").ShouldBeSuccess()).ShouldBeSuccess(),
            Deliveries.Seats(12),
            RemoteAccess.Create(
                "https://meet.example.com/room-1?pwd=a%20b",
                AccessInstructions.Create("The room opens ten minutes early.").ShouldBeSuccess()).ShouldBeSuccess())
            .ShouldBeSuccess();

        var (session, calendar) = Sessions.ReadyDraft(delivery);
        session.ChangeMinimumParticipants(MinimumParticipants.Create(4).ShouldBeSuccess()).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        await AddAsync(session);

        var stored = await ReadAsync(session.Id);

        stored.Status.Should().Be(TrainingSessionStatus.Published);
        stored.Delivery.Should().Be(delivery);
        stored.Delivery!.RemoteAccess!.Url.OriginalString.Should().Be("https://meet.example.com/room-1?pwd=a%20b");
        stored.EnrollmentPeriod.Should().Be(Moments.OpenEnrollment());
        stored.MinimumParticipants.Should().Be(session.MinimumParticipants);
        stored.Occupancy.TakenFor(DeliveryChoice.Remote).Should().Be(1);
        stored.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(0);
        stored.HasEverHadAnEnrollment.Should().BeTrue();
        stored.Occurrences.Should().ContainSingle()
            .Which.Schedule.Should().Be(Moments.ScheduleIn(days: 30));
    }

    /// <summary>An occurrence added to a stored session is inserted, not updated.</summary>
    [Fact]
    public async Task AnOccurrenceAddedToAStoredSession_IsWrittenAsANewRow()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        await AddAsync(session);
        var added = TrainingOccurrenceId.Generate();

        await ChangeAsync(session.Id, stored => TrainingSessionPlanningDomainService.PlanOccurrence(
                stored, calendar, added, Moments.ScheduleIn(days: 31), Moments.Now)
            .ShouldBeSuccess());

        var reread = await ReadAsync(session.Id);
        reread.Occurrences.Select(occurrence => occurrence.Id)
            .Should().BeEquivalentTo([session.OnlyOccurrenceId(), added]);
    }

    /// <summary>An occurrence taken out of its session leaves the database with no other call.</summary>
    [Fact]
    public async Task AnOccurrenceRemovedFromItsSession_LeavesTheStore()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var kept = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, kept, Moments.ScheduleIn(days: 31), Moments.Now)
            .ShouldBeSuccess();
        var removed = session.Occurrences.First(occurrence => occurrence.Id != kept).Id;
        await AddAsync(session);

        await ChangeAsync(session.Id, stored =>
            TrainingSessionPlanningDomainService.RemoveOccurrence(stored, calendar, removed, Moments.Now).ShouldBeSuccess());

        var reread = await ReadAsync(session.Id);
        reread.Occurrences.Should().ContainSingle().Which.Id.Should().Be(kept);

        await using var context = _store.OpenSession();
        (await context.Set<TrainingOccurrence>().CountAsync()).Should().Be(1,
            "an occurrence that left its session is a row nobody can reach anymore");
    }

    /// <summary>A reschedule moves the occurrence and its trace is read back whole.</summary>
    [Fact]
    public async Task ARescheduledOccurrence_ComesBackWithItsHistory()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        await AddAsync(session);
        var occurrenceId = session.OnlyOccurrenceId();
        var movedTo = Moments.ScheduleIn(days: 40);
        var recordedBy = UserId.Generate();
        var note = RescheduleNote.Create("The room is being repainted.").ShouldBeSuccess();

        await ChangeAsync(session.Id, stored => TrainingSessionPlanningDomainService.RescheduleOccurrence(
                stored, calendar, occurrenceId, movedTo, RescheduleReason.Planned, recordedBy, Moments.Now, note)
            .ShouldBeSuccess());

        var occurrence = (await ReadAsync(session.Id)).Occurrences.Single();
        occurrence.Schedule.Should().Be(movedTo);
        occurrence.Reschedules.Should().ContainSingle().Which.Should().Be(
            OccurrenceReschedule.Create(
                Moments.ScheduleIn(days: 30), movedTo, RescheduleReason.Planned, recordedBy, Moments.Now, note)
                .ShouldBeSuccess());
    }

    /// <summary>
    /// A change that only touches an occurrence still writes the session's own row, which is where
    /// the aggregate's version is checked.
    /// </summary>
    [Fact]
    public async Task AChangeToAnOccurrenceAlone_StillWritesTheSessionsRow()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        await AddAsync(session);
        (await ReadAsync(session.Id)).ModifiedOn.Should().BeNull("nothing has changed it yet");

        await ChangeAsync(session.Id, stored => TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                stored, calendar, stored.OnlyOccurrenceId(), Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldBeSuccess());

        (await ReadAsync(session.Id)).ModifiedOn.Should().NotBeNull(
            "the session's row carries the aggregate's version: a change that left it unwritten " +
            "would be a change no concurrent writer could lose to");
    }

    /// <summary>Deleting a session deletes its occurrences.</summary>
    [Fact]
    public async Task ADeletedSession_TakesItsOccurrencesWithIt()
    {
        var (session, _) = Sessions.ReadyDraft();
        await AddAsync(session);

        await using (var context = _store.OpenSession())
        {
            var repository = new TrainingSessionRepository(context);
            var stored = await repository.GetByIdAsync(session.Id);
            repository.Delete(stored!);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var reader = _store.OpenSession();
        (await new TrainingSessionRepository(reader).GetByIdAsync(session.Id)).Should().BeNull();
        (await reader.Set<TrainingOccurrence>().CountAsync()).Should().Be(0);
    }

    /// <summary>A session kept for its participants comes back kept, and refuses a newcomer.</summary>
    [Fact]
    public async Task ASessionKeptForItsParticipants_ComesBackKept()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        await AddAsync(session);

        await ChangeAsync(session.Id, stored => TrainingSessionPlanningDomainService.WithdrawTraining(
            stored, calendar, TrainingWithdrawal.Final, Moments.Now).ShouldBeSuccess());

        var reread = await ReadAsync(session.Id);
        reread.KeptForItsParticipants.Should().BeTrue();
        reread.ReserveSeat(DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SessionKeptForParticipants);
    }

    /// <summary>The sessions of a training are every trainer's, and no other training's.</summary>
    [Fact]
    public async Task TheSessionsOfATraining_AreEveryTrainersAndNoOtherTrainings()
    {
        var training = TrainingId.Generate();
        var first = TrainingSession.CreateDraft(TrainingSessionId.Generate(), training, TrainerId.Generate(), null);
        var second = TrainingSession.CreateDraft(TrainingSessionId.Generate(), training, TrainerId.Generate(), null);
        var (elsewhere, _) = Sessions.Draft();
        await AddAsync(first);
        await AddAsync(second);
        await AddAsync(elsewhere);

        await using var context = _store.OpenSession();
        var found = await new TrainingSessionRepository(context).GetByTrainingIdAsync(training);

        found.Select(session => session.Id).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    /// <summary>The sessions of a trainer are every training's, and no other trainer's.</summary>
    [Fact]
    public async Task TheSessionsOfATrainer_AreEveryTrainingsAndNoOtherTrainers()
    {
        var (first, calendar) = Sessions.ReadyDraft();
        var (second, _) = Sessions.DraftFor(calendar);
        var (elsewhere, _) = Sessions.Draft();
        await AddAsync(first);
        await AddAsync(second);
        await AddAsync(elsewhere);

        await using var context = _store.OpenSession();
        var found = await new TrainingSessionRepository(context).GetByTrainerIdAsync(calendar.Id);

        found.Select(session => session.Id).Should().BeEquivalentTo([first.Id, second.Id]);
        found.Single(session => session.Id == first.Id).Occurrences.Should().ContainSingle(
            "a session is read whole, whichever question found it");
    }

    /// <summary>An identifier nothing answers to reads as no session.</summary>
    [Fact]
    public async Task AnUnknownIdentifier_AnswersNoSession()
    {
        await using var context = _store.OpenSession();

        (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Generate()))
            .Should().BeNull();
    }

    /// <summary>Updating a session the unit of work never saw is refused, not ignored.</summary>
    [Fact]
    public async Task UpdatingASessionTheUnitOfWorkNeverSaw_IsRefused()
    {
        await using var context = _store.OpenSession();
        var repository = new TrainingSessionRepository(context);

        var update = () => repository.Update(Sessions.Draft().Session);

        update.Should().Throw<InvalidOperationException>().WithMessage("*not tracked by the unit of work*");
    }

    /// <summary>A stored delivery the domain refuses fails the read and names its column.</summary>
    [Fact]
    public async Task AStoredDeliveryTheDomainRefuses_FailsTheRead_NamingTheColumn()
    {
        var (session, _) = Sessions.ReadyDraft();
        await AddAsync(session);
        // A complete document, and one no factory would build: a remote session with a capacity
        // for a room it does not have, and no remote room.
        const string refused =
            """{"Mode":"Remote","Location":null,"OnsiteCapacity":5,"RemoteAccess":null}""";
        await _store.ExecuteAsync($"""UPDATE "TrainingSession" SET "Delivery" = {refused}""");

        var read = () => ReadAsync(session.Id);

        (await read.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("The stored Delivery is one the domain refuses*");
    }

    /// <summary>
    /// A delivery stored while a remote room still had a capacity reads as the same delivery
    /// without one: the part is left aside, and no row needs rewriting (ADR 0141).
    /// </summary>
    [Fact]
    public async Task ADeliveryStoredWithARemoteCapacity_StillReads_WithoutIt()
    {
        var (session, _) = Sessions.ReadyDraft();
        await AddAsync(session);
        const string earlier =
            """{"Mode":"Remote","Location":null,"OnsiteCapacity":null,"RemoteAccess":{"Url":"https://meet.example.com/room-1","Instructions":null},"RemoteCapacity":30}""";
        await _store.ExecuteAsync($"""UPDATE "TrainingSession" SET "Delivery" = {earlier}""");

        var stored = await ReadAsync(session.Id);

        stored.Delivery.Should().Be(Deliveries.Remote());
    }

    /// <summary>A column that no longer holds a document fails the read and names its column.</summary>
    [Fact]
    public async Task AStoredDeliveryThatIsNoDocument_FailsTheRead_NamingTheColumn()
    {
        var (session, _) = Sessions.ReadyDraft();
        await AddAsync(session);
        const string prose = "onsite, ten seats";
        await _store.ExecuteAsync($"""UPDATE "TrainingSession" SET "Delivery" = {prose}""");

        var read = () => ReadAsync(session.Id);

        (await read.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("The stored Delivery is not the document this application writes*");
    }

    private async Task AddAsync(TrainingSession session)
    {
        await using var context = _store.OpenSession();
        new TrainingSessionRepository(context).Add(session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task ChangeAsync(TrainingSessionId id, Action<TrainingSession> change)
    {
        await using var context = _store.OpenSession();
        var repository = new TrainingSessionRepository(context);
        var stored = await repository.GetByIdAsync(id);

        change(stored!);

        repository.Update(stored!);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<TrainingSession> ReadAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return (await new TrainingSessionRepository(context).GetByIdAsync(id))!;
    }
}
