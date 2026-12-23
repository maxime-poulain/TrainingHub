using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangePrice;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;

/// <summary>
/// Drafts built through the commands, in the states the publication tests start from.
/// </summary>
public static class ReadyDrafts
{
    /// <summary>
    /// A draft of the caller's that says everything publication asks of the session itself: one
    /// occurrence on 15 March 2027, an onsite delivery, an enrollment period closing before it,
    /// and a minimum.
    /// </summary>
    /// <remarks>
    /// The database these tests run against generates no row version, so every edit names the
    /// empty one the session was born with.
    /// </remarks>
    /// <param name="fixture">The fixture the commands run in.</param>
    /// <param name="roomCode">A managed room when supplied.</param>
    /// <returns>The identifier of the draft.</returns>
    public static async Task<Guid> AReadyDraftAsync(this TrainingSessionCommandTestFixture fixture, string? roomCode = null)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        var create = new CreateTrainingSessionCommand { TrainingId = fixture.ATrainingOwnedBy(fixture.Caller) };
        Result[] steps =
        [
            await fixture.SendAsync(create),
            await fixture.SendAsync(new PlanTrainingOccurrenceCommand
            {
                TrainingSessionId = create.TrainingSessionId,
                Day = new DateOnly(2027, 3, 15),
                StartsAt = new TimeOnly(9, 0),
                EndsAt = new TimeOnly(12, 0)
            }),
            await fixture.SendAsync(new ChangeTrainingSessionDeliveryCommand
            {
                TrainingSessionId = create.TrainingSessionId,
                Mode = "Onsite",
                Place = new TrainingLocationParts { RoomCode = roomCode, Street = "Rue de la Loi 16", PostalCode = "1000", City = "Brussels" },
                OnsiteCapacity = 12
            }),
            await fixture.SendAsync(new ChangeTrainingSessionEnrollmentPeriodCommand
            {
                TrainingSessionId = create.TrainingSessionId,
                OpensOn = new DateOnly(2027, 2, 1),
                OpensAt = new TimeOnly(9, 0),
                ClosesOn = new DateOnly(2027, 3, 10),
                ClosesAt = new TimeOnly(18, 0)
            }),
            await fixture.SendAsync(new ChangeTrainingSessionMinimumParticipantsCommand
            {
                TrainingSessionId = create.TrainingSessionId,
                MinimumParticipants = 4
            }),
            await fixture.SendAsync(new ChangeTrainingSessionPriceCommand
            {
                TrainingSessionId = create.TrainingSessionId,
                AmountExcludingVat = 450m,
                VatRate = 21
            }),
        ];

        foreach (var result in steps)
        {
            result.ShouldBeSuccess();
        }

        return create.TrainingSessionId;
    }
    /// <summary>
    /// A published session of the caller's, as <see cref="AReadyDraftAsync"/> describes it: twelve
    /// seats on site, open for enrollment at <see cref="Moments.Now"/>.
    /// </summary>
    /// <param name="fixture">The fixture the session is created in.</param>
    /// <returns>The identifier of the session.</returns>
    public static async Task<Guid> APublishedSessionAsync(this TrainingSessionCommandTestFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        var trainingSessionId = await fixture.AReadyDraftAsync();
        (await fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = trainingSessionId })).ShouldBeSuccess();

        return trainingSessionId;
    }

    /// <summary>
    /// A published session of the caller's over two days, 15 and 16 March 2027, delivered both
    /// ways: the room of <see cref="AReadyDraftAsync"/> and a remote room, so that a participant
    /// may change seat for one day (ADR 0142).
    /// </summary>
    /// <param name="fixture">The fixture the session is created in.</param>
    /// <param name="onsiteCapacity">The seats of the room.</param>
    /// <param name="secondDay">The second day, when it is not 16 March.</param>
    /// <returns>The identifier of the session.</returns>
    public static async Task<Guid> APublishedHybridSessionOverTwoDaysAsync(
        this TrainingSessionCommandTestFixture fixture,
        int onsiteCapacity = 12,
        DateOnly? secondDay = null)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        var trainingSessionId = await fixture.AReadyDraftAsync();
        Result[] steps =
        [
            await fixture.SendAsync(new PlanTrainingOccurrenceCommand
            {
                TrainingSessionId = trainingSessionId,
                Day = secondDay ?? new DateOnly(2027, 3, 16),
                StartsAt = new TimeOnly(9, 0),
                EndsAt = new TimeOnly(12, 0)
            }),
            await fixture.SendAsync(new ChangeTrainingSessionDeliveryCommand
            {
                TrainingSessionId = trainingSessionId,
                Mode = "Hybrid",
                Place = new TrainingLocationParts { Street = "Rue de la Loi 16", PostalCode = "1000", City = "Brussels" },
                OnsiteCapacity = onsiteCapacity,
                RemoteRoom = new RemoteAccessParts { Url = "https://meet.example.com/session" }
            }),
            await fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = trainingSessionId }),
        ];

        foreach (var result in steps)
        {
            result.ShouldBeSuccess();
        }

        return trainingSessionId;
    }
}
