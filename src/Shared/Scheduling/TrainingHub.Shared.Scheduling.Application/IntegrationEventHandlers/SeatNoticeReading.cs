using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// What a notice about a seat reads before it is composed: the accounts it goes to and names, and
/// the session as the fact describes it (ADR 0136).
/// </summary>
/// <remarks>
/// Shared by the four consumers of a seat taken or given back, and by the two of a seat changed for
/// one occurrence (ADR 0143). Each still composes and sends its own email, from the language and
/// the address of the account it read here (ADR 0091).
/// </remarks>
internal static class SeatNoticeReading
{
    /// <summary>
    /// Reads the trainer to tell, the participant to name and the seat, or nothing when either
    /// account is gone, which is logged rather than retried (ADR 0033).
    /// </summary>
    internal static async Task<TrainerReading?> ForTheTrainerAsync(
        IParticipantSeatFact fact,
        ITrainerAccountQuery trainerQuery,
        IParticipantAccountQuery participantQuery,
        ITrainingTitleQuery titleQuery,
        ILogger logger,
        CancellationToken cancellationToken)
        => await AccountsAsync(
                (fact.EnrollmentId, fact.TrainerId, fact.ParticipantId), trainerQuery, participantQuery, logger, cancellationToken)
            is { } accounts
            ? new TrainerReading(
                accounts.Trainer,
                accounts.TrainerName,
                accounts.Participant,
                await SeatOfAsync(fact, titleQuery, cancellationToken))
            : null;

    /// <summary>
    /// Reads the trainer to tell and the participant to name, or nothing when either account is
    /// gone, which is logged rather than retried (ADR 0033).
    /// </summary>
    internal static async Task<TrainerAccounts?> AccountsAsync(
        (Guid EnrollmentId, Guid TrainerId, Guid ParticipantId) parties,
        ITrainerAccountQuery trainerQuery,
        IParticipantAccountQuery participantQuery,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var trainer = await trainerQuery.GetByTrainerIdAsync(parties.TrainerId, cancellationToken);
        var participant = await participantQuery.GetByParticipantIdAsync(parties.ParticipantId, cancellationToken);

        if (trainer is null || participant is null)
        {
            logger.LogWarning(
                "Enrollment {EnrollmentId} changed but its trainer {TrainerId} or its participant {ParticipantId} has no account to name.",
                parties.EnrollmentId,
                parties.TrainerId,
                parties.ParticipantId);
            return null;
        }

        return new TrainerAccounts(trainer, $"{trainer.Firstname} {trainer.Lastname}", participant.Addressee);
    }

    /// <summary>
    /// Writes a change of seat for one occurrence as a notice says it, under the training's title
    /// as it is now (ADR 0143).
    /// </summary>
    internal static async Task<SeatChangeNotice> ChangeOfAsync(
        ParticipantChangedSeatIntegrationEvent fact,
        ITrainingTitleQuery titleQuery,
        CancellationToken cancellationToken)
        => new(
            await titleQuery.TitleOfAsync(fact.TrainingId, cancellationToken),
            new NoticeSchedule(fact.StartsAt, fact.EndsAt),
            fact.Seat,
            fact.RoomSeatsTaken,
            fact.RoomSeats);

    /// <summary>
    /// Reads the member to confirm the seat to, or nothing when the account is gone.
    /// </summary>
    internal static async Task<MemberReading?> ForTheMemberAsync(
        IParticipantSeatFact fact,
        IParticipantAccountQuery participantQuery,
        ITrainingTitleQuery titleQuery,
        CancellationToken cancellationToken)
    {
        var participant = await participantQuery.GetByParticipantIdAsync(fact.ParticipantId, cancellationToken);

        return participant is null
            ? null
            : new MemberReading(participant, await SeatOfAsync(fact, titleQuery, cancellationToken));
    }

    private static async Task<SeatNotice> SeatOfAsync(
        IParticipantSeatFact fact,
        ITrainingTitleQuery titleQuery,
        CancellationToken cancellationToken)
        => new(
            await titleQuery.TitleOfAsync(fact.TrainingId, cancellationToken),
            fact.StartsAt,
            fact.Seat,
            fact.SeatsTaken,
            fact.Seats);
}

/// <summary>The two accounts a trainer's notice reads.</summary>
/// <param name="Trainer">The trainer's account.</param>
/// <param name="TrainerName">The trainer's name, as the greeting says it.</param>
/// <param name="Participant">The participant's name, or their address when the account states none.</param>
internal sealed record TrainerAccounts(TrainerAccountDto Trainer, string TrainerName, string Participant);

/// <summary>What the trainer's notice is composed from.</summary>
/// <param name="Trainer">The trainer's account.</param>
/// <param name="TrainerName">The trainer's name, as the greeting says it.</param>
/// <param name="Participant">The participant's name, or their address when the account states none.</param>
/// <param name="Seat">The session and the seats.</param>
internal sealed record TrainerReading(TrainerAccountDto Trainer, string TrainerName, string Participant, SeatNotice Seat);

/// <summary>What the member's confirmation is composed from.</summary>
/// <param name="Member">The member's account.</param>
/// <param name="Seat">The session and the seat.</param>
internal sealed record MemberReading(ParticipantAccountDto Member, SeatNotice Seat);
