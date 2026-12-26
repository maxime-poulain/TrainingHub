using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// What a notice needs in order to reach one participant of a session and address them by name.
/// </summary>
/// <param name="EmailAddress">The address of the account the participant signs in with.</param>
/// <param name="Firstname">Their first name, or <see langword="null"/> when the account states none.</param>
/// <param name="Lastname">Their last name, or <see langword="null"/> when the account states none.</param>
/// <param name="Language">
/// The language the account reads in, or <see langword="null"/> when it stated none. It rides
/// beside the address for ADR 0091's reason: whoever a notice reaches is resolved here, so the
/// language they read is resolved here too.
/// </param>
public sealed record ParticipantAccountDto(
    string EmailAddress,
    string? Firstname,
    string? Lastname,
    string? Language)
{
    /// <summary>The account used to address a simulated logistics text.</summary>
    public Guid AccountId { get; init; }

    /// <summary>The enrollment that ended with the session, for a cancellation notice.</summary>
    public Guid? CanceledEnrollmentId { get; init; }

    /// <summary>Whether they may still decline the class a notice moves (ADR 0196).</summary>
    public bool MayDecline { get; init; }

    /// <summary>
    /// Whether they agreed to a price for the seat a notice is about, so that part of it can be owed
    /// back. False for a free session, and wherever the read does not know the seat: a notice never
    /// promises a refund it cannot vouch for (FIN-02).
    /// </summary>
    public bool SeatHasAPrice { get; init; }

    /// <summary>
    /// Who a greeting addresses: the account holder's name, or their address when the account
    /// states no name, which a member who registered before names were asked for may not.
    /// </summary>
    public string Addressee => Firstname is null || Lastname is null ? EmailAddress : $"{Firstname} {Lastname}";
}

/// <summary>The current schedule and confirmed recipients of a session kept after unpublication.</summary>
public sealed record MaintainedSessionDto(Guid TrainingId, DateTimeOffset StartsAt, IReadOnlyList<ParticipantAccountDto> Participants);

/// <summary>Accounts and assigned trainers with a simultaneous class in another session.</summary>
public sealed record OverlappingCommitmentsDto(IReadOnlyList<Guid> Participants, IReadOnlyList<Guid> Trainers)
{
    /// <summary>Short trips by recipient, for their private notices only.</summary>
    public IReadOnlyDictionary<Guid, string> Travel { get; init; } = new Dictionary<Guid, string>();
}

/// <summary>
/// Whoever wrote an answer the administration removed, for the notice sent to them and to nobody else (ADR 0222).
/// </summary>
/// <param name="Account">Their account.</param>
/// <param name="TrainingId">The training the answer was about, or <see langword="null"/> once it is forgotten.</param>
/// <param name="AboutTheTrainer">Whether the comment that led to the removal was about the trainer.</param>
/// <param name="Cost">What the removal costs them, as it was decided.</param>
public sealed record WarnedAuthorDto(
    ParticipantAccountDto Account, Guid? TrainingId, bool AboutTheTrainer, RemovalCostDto Cost);

/// <summary>
/// A class held in another place, and whom to tell (ADR 0195).
/// </summary>
/// <param name="Class">When it takes place, and where.</param>
/// <param name="MayFollowRemotely">Whether the session also has a remote room.</param>
/// <param name="Participants">The confirmed participants who hold a seat in the room for that class.</param>
public sealed record VenueChangeRecipientsDto(
    MovedClassNotice Class, bool MayFollowRemotely, IReadOnlyList<ParticipantAccountDto> Participants)
{
    /// <summary>
    /// The trainers who have an accommodation request to check again in the new place, by
    /// identifier, empty when there is none. Neither the need nor whose it is (ADR 0202).
    /// </summary>
    public IReadOnlyList<Guid> TrainersWithRequestsToCheck { get; init; } = [];
}

/// <summary>
/// Reads the accounts of the members who hold a seat in a session, or held one when it was
/// canceled, for the notices a cancellation or a moved occurrence produces.
/// </summary>
/// <remarks>
/// <para>
/// It exists because who is enrolled is not part of a fact. A cancellation is about the session;
/// who to tell is a routing detail resolved when the notice is sent — which, behind an outbox, is
/// not when the decision committed — exactly as the account behind a sanctioned trainer is
/// (ADR 0056, ADR 0132).
/// </para>
/// <para>
/// A read port rather than a repository question, because a consumer of a fact reads no aggregate:
/// nothing on this path changes an enrollment (<c>NoIntegrationEventConsumer_ReadsThroughARepository</c>).
/// </para>
/// </remarks>
public interface IParticipantAccountQuery
{
    /// <summary>
    /// Reads where a class was moved to and whom to tell, as long as that change is still the one in
    /// force (ADR 0195).
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The class that moved.</param>
    /// <param name="changedAt">When the change to announce was confirmed.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>
    /// The class, its place and the confirmed participants who hold a seat in its room, or
    /// <see langword="null"/> when there is nothing left to announce: the class moved again, awaits a
    /// new date, has started, or was called off.
    /// </returns>
    Task<VenueChangeRecipientsDto?> GetForVenueChangeAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    /// <summary>Check a moved appointment only while it is still current.</summary>
    Task<OverlappingCommitmentsDto> GetOverlappingCommitmentsAsync(
        Guid sessionId, Guid occurrenceId, DateTimeOffset start, DateTimeOffset end,
        CancellationToken cancellationToken);

    /// <summary>Reads the current start and recipients only while the maintained session is still running or upcoming.</summary>
    Task<MaintainedSessionDto?> GetMaintainedSessionAsync(
        Guid trainingSessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads who is told that one occurrence moved: the confirmed participants who still attend it,
    /// each with whether they may decline its new start (ADR 0196) and whether their seat has a price.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence that moved.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Their accounts; empty when nobody attends it.</returns>
    Task<IReadOnlyList<ParticipantAccountDto>> GetForRescheduleAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads confirmed accounts only while the postponed occurrence still has its original start.
    /// A retry after a dated move must not say that the new date is unknown.
    /// </summary>
    Task<IReadOnlyList<ParticipantAccountDto>> GetForPostponementAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        DateTimeOffset startsAt,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The confirmed accounts that had enrolled before an occurrence was called off, each with
    /// whether their seat has a price. Whoever enrolled since agreed to a session without it.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence it called off.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    Task<IReadOnlyList<ParticipantAccountDto>> GetForOccurrenceCancellationAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The accounts holding a seat in the session, in no promised order; an account with no
    /// address on file is left out, since no notice can reach it.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    Task<IReadOnlyList<ParticipantAccountDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the accounts of the members who hold a confirmed seat in a session's remote room on at
    /// least one of its occurrences (ADR 0142), for the notice that its room changed (ADR 0139).
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The accounts, each with its address, name and language.</returns>
    Task<IReadOnlyList<ParticipantAccountDto>> GetRemoteByTrainingSessionIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the account of one member, for the notices about a seat they took or gave back
    /// (ADR 0136).
    /// </summary>
    /// <param name="participantId">The member's account.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The account, or <see langword="null"/> when it is gone or has no address to write to.</returns>
    Task<ParticipantAccountDto?> GetByParticipantIdAsync(
        Guid participantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the account of one member with whether the seat of their enrollment has a price, for a
    /// notice that says what is owed for it. The fact carries no price: it is read here (ADR 0132).
    /// </summary>
    /// <param name="enrollmentId">Their enrollment.</param>
    /// <param name="participantId">The member's account.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The account, or <see langword="null"/> when it is gone or has no address to write to.</returns>
    Task<ParticipantAccountDto?> GetByEnrollmentIdAsync(
        Guid enrollmentId,
        Guid participantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads whom to warn about an answer the administration removed. The fact does not say who that is: it is read here,
    /// for the notice alone (ADR 0222).
    /// </summary>
    /// <param name="removedAnswerId">The answer removed.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The warning and its reader, or <see langword="null"/> when nobody can be written to.</returns>
    Task<WarnedAuthorDto?> GetByRemovedAnswerIdAsync(Guid removedAnswerId, CancellationToken cancellationToken = default);
}
