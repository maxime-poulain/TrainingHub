using System.Text.Json.Nodes;
using AwesomeAssertions;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.Outbox;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Outbox;

/// <summary>
/// The serializer, held to its round trip for every registered event.
/// </summary>
/// <remarks>
/// This is the write side proving the read side in advance: the delivery worker does not exist
/// yet, and these are the tests that keep "the worker will be able to read what was stored" a fact
/// rather than a hope. Record equality compares every property, so a member that stops
/// round-tripping — renamed, computed, ignored — fails by name.
/// </remarks>
public sealed class IntegrationEventSerializerTests
{
    // The single source both the theory and its completeness guard read: one hand-built instance
    // of each registered integration event.
    private static readonly IntegrationEvent[] Instances =
    [
        new TrainerCreatedIntegrationEvent(Guid.NewGuid(), "John", "Doe", "john.doe@example.com", "en"),
        new TrainerContactEmailChangedIntegrationEvent(Guid.NewGuid(), "old@example.com", "new@example.com", "en"),
        new TrainerSuspendedIntegrationEvent(Guid.NewGuid(), "Repeated breaches of the content policy."),
        new TrainerReinstatedIntegrationEvent(Guid.NewGuid()),
        new TrainerContactedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), "Ada", "Lovelace", "ada@example.com", "Is this course running in June?"),
        new TrainingCreatedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingEditedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingTransferredIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new TrainingPublishedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingUnpublishedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingWithheldIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), "A withheld training", "Misleading claims."),
        new TrainingDeletedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainerDeletedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new PasswordResetRequestedIntegrationEvent("grace.hopper@example.org"),
        new EmailVerificationRequestedIntegrationEvent(Guid.NewGuid()),
        new PasswordChangedIntegrationEvent(Guid.NewGuid(), "grace.hopper@example.org", "grace.hopper", "en"),
        new AccountErasedIntegrationEvent(Guid.NewGuid(), "grace.hopper@example.org", "grace.hopper", "en", ErasedAt: DateTimeOffset.UnixEpoch),
        new TrainingSessionMaintainedIntegrationEvent(Guid.NewGuid()),
        new TrainingSessionCompletedIntegrationEvent(Guid.NewGuid()),
        new TrainingSessionCanceledIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "TrainerUnavailable", false, new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.FromHours(1))),
        new TrainingOccurrenceVenueChangedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new TrainingOccurrenceCanceledIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "VenueUnavailable", DateTimeOffset.UnixEpoch, WasAskedBack: true),
        new TrainingOccurrencePostponedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new TrainingOccurrenceRescheduledIntegrationEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.FromHours(1)),
            new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.FromHours(1)),
            new DateTimeOffset(2027, 3, 2, 9, 0, 0, TimeSpan.FromHours(1)),
            new DateTimeOffset(2027, 3, 2, 12, 0, 0, TimeSpan.FromHours(1)),
            "Unforeseen"),
        new ParticipantEnrolledIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Onsite", 3, 12, DateTimeOffset.UnixEpoch),
        new SeatOfferedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new TrainerReplacementChangedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Accepted", DateTimeOffset.UnixEpoch),
        new EnrollmentRefusedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new ParticipantDeclinedOccurrenceIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(3)),
        new ParticipationBreakRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(14)),
        new ParticipationBreakDecidedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, 2,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(14)),
        new MakeUpChangedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Proposed",
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(14), DateTimeOffset.UnixEpoch.AddDays(1), DateTimeOffset.UnixEpoch.AddDays(90),
            "Remote"),
        new ParticipantReturnedFromBreakIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, DateTimeOffset.UnixEpoch),
        new RoomClosureAffectedSessionIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new NewDateReminderDueIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)),
        new NewDateEscalationDueIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)),
        new ParticipantLeftIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new ParticipantWithdrewIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Remote", 0, 20, DateTimeOffset.UnixEpoch),
        new TrainingSessionRemoteAccessChangedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new EnrollmentReconfirmationDueIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new FeedbackReminderDueIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new AnswerRemovedIntegrationEvent(Guid.NewGuid()),
        new TrainingOccurrenceReminderDueIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new ParticipantChangedSeatIntegrationEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Remote",
            "Onsite",
            7,
            12,
            DateTimeOffset.UnixEpoch.AddDays(3),
            DateTimeOffset.UnixEpoch.AddDays(3).AddHours(8),
            DateTimeOffset.UnixEpoch),
    ];

    /// <summary>One instance of each registered integration event, as theory rows.</summary>
    public static TheoryData<IntegrationEvent> RegisteredEvents() => [.. Instances];

    /// <summary>
    /// Every registered event, survives the round trip whole.
    /// </summary>
    /// <param name="integrationEvent">The event instance to push through the round trip.</param>
    [Theory]
    [MemberData(nameof(RegisteredEvents))]
    public void EveryRegisteredEvent_SurvivesTheRoundTripWhole(IntegrationEvent integrationEvent)
    {
        var (name, version) = IntegrationEventTypes.NameOf(integrationEvent.GetType());

        var payload = IntegrationEventSerializer.Serialize(integrationEvent);
        var roundTripped = IntegrationEventSerializer.Deserialize(name, version, payload);

        roundTripped.Should().Be(integrationEvent);
    }

    /// <summary>
    /// ENR-53. A seat taken or given back while every occurrence awaits a new date carries no
    /// start, and survives the round trip without one: the absence is the fact, never a default
    /// instant a notice would print as a day (ADR 0186).
    /// </summary>
    [Fact]
    public void ASeatFactWithoutAStart_SurvivesTheRoundTripWithoutOne()
    {
        IntegrationEvent[] facts =
        [
            new ParticipantEnrolledIntegrationEvent(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Onsite", 3, 12, null),
            new ParticipantWithdrewIntegrationEvent(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Remote", 0, null, null)
        ];

        foreach (var fact in facts)
        {
            var (name, version) = IntegrationEventTypes.NameOf(fact.GetType());

            var roundTripped = IntegrationEventSerializer.Deserialize(name, version, IntegrationEventSerializer.Serialize(fact));

            roundTripped.Should().Be(fact);
            roundTripped.Should().BeAssignableTo<IParticipantSeatFact>().Which.StartsAt.Should().BeNull();
        }
    }

    /// <summary>NOT-41. A make-up fact stored before it told the seat held is still delivered, and says no seat.</summary>
    [Fact]
    public void AMakeUpFactStoredWithoutItsSeat_IsStillRead()
    {
        var fact = Instances.OfType<MakeUpChangedIntegrationEvent>().Single();
        var (name, version) = IntegrationEventTypes.NameOf(fact.GetType());
        var stored = JsonNode.Parse(IntegrationEventSerializer.Serialize(fact))!.AsObject();
        stored.Remove("Seat").Should().BeTrue();

        IntegrationEventSerializer.Deserialize(name, version, stored.ToJsonString()).Should().Be(fact with { Seat = null });
    }

    /// <summary>NOT-55. A canceled class stored before it told of a request to give it back is still delivered, and says none ended.</summary>
    [Fact]
    public void ACanceledClassStoredWithoutItsRequest_IsStillRead()
    {
        var fact = Instances.OfType<TrainingOccurrenceCanceledIntegrationEvent>().Single();
        var (name, version) = IntegrationEventTypes.NameOf(fact.GetType());
        var stored = JsonNode.Parse(IntegrationEventSerializer.Serialize(fact))!.AsObject();
        stored.Remove("WasAskedBack").Should().BeTrue();

        IntegrationEventSerializer.Deserialize(name, version, stored.ToJsonString()).Should().Be(fact with { WasAskedBack = false });
    }

    /// <summary>
    /// A payload, is never empty braces.
    /// </summary>
    /// <remarks>
    /// The one bug this serializer is built around: serializing by the declared interface type
    /// writes the interface's properties — none — and every payload becomes <c>{}</c>. The round
    /// trip alone would not catch it if deserialization defaulted the members back.
    /// </remarks>
    [Theory]
    [MemberData(nameof(RegisteredEvents))]
    public void APayload_IsNeverEmptyBraces(IntegrationEvent integrationEvent) =>
        IntegrationEventSerializer.Serialize(integrationEvent).Should().NotBe("{}");

    /// <summary>
    /// The theory above, covers every registered event.
    /// </summary>
    /// <remarks>
    /// The vacuity guard for the round trip: without it, a fifth integration event would be
    /// registered, stored in production, and never once proven readable — the theory would stay
    /// green by testing the four it already knows.
    /// </remarks>
    [Fact]
    public void TheTheoryAbove_CoversEveryRegisteredEvent()
    {
        var covered = Instances
            .Select(instance => instance.GetType())
            .ToHashSet();

        covered.Should().BeEquivalentTo(
            IntegrationEventTypes.All,
            "every event the registry names must appear once in the round-trip theory's data");
    }
}
