namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// The stable wire identity of every integration event: name and version on one side, CLR type on
/// the other.
/// </summary>
/// <remarks>
/// Written out rather than derived. A CLR type name changes with a refactoring; a wire name written
/// in this table changes only when somebody edits the table, which is what makes it safe to store
/// and read back years later. The map is deliberately not built by scanning an assembly — an
/// implicit convention is exactly the kind of decision nobody reviews — and its completeness is
/// enforced by an architecture rule rather than at first use
/// (<c>EveryIntegrationEvent_HasAStableName</c>).
/// <para>
/// Versioning: an additive, non-breaking payload change keeps its entry; a breaking change
/// registers the new shape under a bumped version, and the old entry stays until no stored message
/// carries it (ADR 0024).
/// </para>
/// </remarks>
public static class IntegrationEventTypes
{
    private static readonly IReadOnlyDictionary<Type, (string Name, int Version)> Registered =
        new Dictionary<Type, (string, int)>
        {
            [typeof(TrainerCreatedIntegrationEvent)] = ("TrainerCreated", 1),
            [typeof(TrainerContactEmailChangedIntegrationEvent)] = ("TrainerContactEmailChanged", 1),
            [typeof(TrainerSuspendedIntegrationEvent)] = ("TrainerSuspended", 1),
            [typeof(TrainerReinstatedIntegrationEvent)] = ("TrainerReinstated", 1),
            [typeof(TrainerContactedIntegrationEvent)] = ("TrainerContacted", 1),
            [typeof(TrainingCreatedIntegrationEvent)] = ("TrainingCreated", 1),
            [typeof(TrainingEditedIntegrationEvent)] = ("TrainingEdited", 1),
            [typeof(TrainingTransferredIntegrationEvent)] = ("TrainingTransferred", 1),
            [typeof(TrainingPublishedIntegrationEvent)] = ("TrainingPublished", 1),
            [typeof(TrainingUnpublishedIntegrationEvent)] = ("TrainingUnpublished", 1),
            [typeof(TrainingWithheldIntegrationEvent)] = ("TrainingWithheld", 1),
            [typeof(TrainingDeletedIntegrationEvent)] = ("TrainingDeleted", 1),
            [typeof(TrainerDeletedIntegrationEvent)] = ("TrainerDeleted", 1),
            [typeof(PasswordResetRequestedIntegrationEvent)] = ("PasswordResetRequested", 1),
            [typeof(EmailVerificationRequestedIntegrationEvent)] = ("EmailVerificationRequested", 1),
            [typeof(PasswordChangedIntegrationEvent)] = ("PasswordChanged", 1),
            [typeof(AccountErasedIntegrationEvent)] = ("AccountErased", 1),
            [typeof(TrainingSessionMaintainedIntegrationEvent)] = ("TrainingSessionMaintained", 1),
            [typeof(TrainingSessionCompletedIntegrationEvent)] = ("TrainingSessionCompleted", 1),
            [typeof(TrainingSessionCanceledIntegrationEvent)] = ("TrainingSessionCanceled", 1),
            [typeof(TrainingOccurrenceCanceledIntegrationEvent)] = ("TrainingOccurrenceCanceled", 1),
            [typeof(TrainingOccurrenceVenueChangedIntegrationEvent)] = ("TrainingOccurrenceVenueChanged", 1),
            [typeof(TrainingOccurrencePostponedIntegrationEvent)] = ("TrainingOccurrencePostponed", 1),
            [typeof(TrainingOccurrenceRescheduledIntegrationEvent)] = ("TrainingOccurrenceRescheduled", 1),
            [typeof(ParticipantEnrolledIntegrationEvent)] = ("ParticipantEnrolled", 1),
            [typeof(TrainerReplacementChangedIntegrationEvent)] = ("TrainerReplacementChanged", 1),
            [typeof(EnrollmentRefusedIntegrationEvent)] = ("EnrollmentRefused", 1),
            [typeof(AnswerRemovedIntegrationEvent)] = ("AnswerRemoved", 1),
            [typeof(SeatOfferedIntegrationEvent)] = ("SeatOffered", 1),
            [typeof(ParticipantDeclinedOccurrenceIntegrationEvent)] = ("ParticipantDeclinedOccurrence", 1),
            [typeof(ParticipationBreakRequestedIntegrationEvent)] = ("ParticipationBreakRequested", 1),
            [typeof(ParticipationBreakDecidedIntegrationEvent)] = ("ParticipationBreakDecided", 1),
            [typeof(ParticipantReturnedFromBreakIntegrationEvent)] = ("ParticipantReturnedFromBreak", 1),
            [typeof(MakeUpChangedIntegrationEvent)] = ("MakeUpChanged", 1),
            [typeof(RoomClosureAffectedSessionIntegrationEvent)] = ("RoomClosureAffectedSession", 1),
            [typeof(NewDateReminderDueIntegrationEvent)] = ("NewDateReminderDue", 1),
            [typeof(NewDateEscalationDueIntegrationEvent)] = ("NewDateEscalationDue", 1),
            [typeof(ParticipantLeftIntegrationEvent)] = ("ParticipantLeft", 1),
            [typeof(ParticipantWithdrewIntegrationEvent)] = ("ParticipantWithdrew", 1),
            [typeof(TrainingSessionRemoteAccessChangedIntegrationEvent)] = ("TrainingSessionRemoteAccessChanged", 1),
            [typeof(EnrollmentReconfirmationDueIntegrationEvent)] = ("EnrollmentReconfirmationDue", 1),
            [typeof(TrainingOccurrenceReminderDueIntegrationEvent)] = ("TrainingOccurrenceReminderDue", 1),
            [typeof(FeedbackReminderDueIntegrationEvent)] = ("FeedbackReminderDue", 1),
            [typeof(ParticipantChangedSeatIntegrationEvent)] = ("ParticipantChangedSeat", 1),
        };

    /// <summary>
    /// Every registered integration event type — what the completeness rule and the round-trip
    /// tests enumerate.
    /// </summary>
    public static IReadOnlyCollection<Type> All => [.. Registered.Keys];

    /// <summary>
    /// The stable name and version under which <paramref name="type"/> travels.
    /// </summary>
    /// <param name="type">The integration event type to look up.</param>
    public static (string Name, int Version) NameOf(Type type) =>
        Registered.TryGetValue(type, out var identity)
            ? identity
            : throw new InvalidOperationException(
                $"{type.Name} is not registered in {nameof(IntegrationEventTypes)}. Every integration " +
                "event carries a stable wire name declared here — add an entry, and the architecture " +
                "rule that should have caught this earlier will tell you if the two ever drift again.");

    /// <summary>
    /// The CLR type a stored message with this <paramref name="name"/> and
    /// <paramref name="version"/> deserializes into — the delivery worker's read path.
    /// </summary>
    /// <param name="name">The stable name found on the envelope.</param>
    /// <param name="version">The version found on the envelope.</param>
    public static Type Resolve(string name, int version) =>
        Registered.SingleOrDefault(entry => entry.Value == (name, version)).Key
        ?? throw new InvalidOperationException(
            $"No integration event is registered as '{name}' v{version}. Either the message was " +
            "written by a newer schema than this code knows, or an entry was removed while stored " +
            "messages still carry it — entries outlive the events they name (ADR 0024).");
}
