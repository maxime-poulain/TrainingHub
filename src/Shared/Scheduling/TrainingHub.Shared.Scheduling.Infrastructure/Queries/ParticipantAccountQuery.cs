using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// Two stores, and two contexts for it, as the trainer's account query in the Catalog takes: who
/// holds a seat is a row of <see cref="SchedulingDbContext"/>, and the address, the name and the
/// language are columns of <see cref="TrainingIdentityDbContext"/>, which no context owns. Neither
/// has been taught about the other, so this costs two round-trips per notice, one of them an
/// <c>IN</c> over the session's participants.
/// <para>
/// Nothing is tracked: this runs in the scope the delivery worker opened, and that change tracker
/// has no business holding an enrollment nobody is going to change.
/// </para>
/// </remarks>
public sealed class ParticipantAccountQuery(
    SchedulingDbContext schedulingDbContext,
    TrainingIdentityDbContext identityContext)
    : IParticipantAccountQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipantAccountDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);

        var participants = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Canceled))
            .Select(enrollment => new { enrollment.Participant, enrollment.Id, enrollment.CanceledAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (participants.Count == 0)
        {
            return [];
        }

        var canceled = participants
            .Where(item => item.CanceledAt.HasValue)
            .ToDictionary(item => item.Participant.Value, item => item.Id.Value);
        return await AccountsOfAsync(participants.ConvertAll(item => item.Participant.Value), cancellationToken, canceled)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipantAccountDto>> GetRemoteByTrainingSessionIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);

        var occurrences = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == sessionId)
            .SelectMany(session => session.Occurrences.Select(occurrence => occurrence.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Whoever follows at least one occurrence remotely opens the remote room, whichever seat they
        // enrolled in (ADR 0142). The seat held for an occurrence is read from the enrollment's changes, one
        // stored document, so the session's enrollments are read whole and judged here.
        var enrollments = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId
                                 && enrollment.Status == EnrollmentStatus.Confirmed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var participants = enrollments
            .Where(enrollment => enrollment.SeatsHeldOver(occurrences).Contains(DeliveryChoice.Remote.Name))
            .Select(enrollment => enrollment.Participant)
            .ToList();

        return participants.Count == 0
            ? []
            : await AccountsOfAsync(participants.ConvertAll(participant => participant.Value), cancellationToken)
                .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ParticipantAccountDto?> GetByParticipantIdAsync(
        Guid participantId,
        CancellationToken cancellationToken = default)
        => (await AccountsOfAsync([participantId], cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    private async Task<IReadOnlyList<ParticipantAccountDto>> AccountsOfAsync(
        List<Guid> userIds,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<Guid, Guid>? canceled = null)
    {
        // The address, the name and the language in one projection: a notice needs all three, and
        // they are columns of the same store (ADR 0091). The name and the preference are outer
        // joins, because an account that never stated either still has to be written to.
        var accounts = await identityContext.Users
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && user.Email != null && user.Email != "")
            .Select(user => new
            {
                user.Id,
                Email = user.Email!,
                Firstname = identityContext.Set<AccountName>()
                    .Where(name => name.UserId == user.Id)
                    .Select(name => name.Firstname)
                    .FirstOrDefault(),
                Lastname = identityContext.Set<AccountName>()
                    .Where(name => name.UserId == user.Id)
                    .Select(name => name.Lastname)
                    .FirstOrDefault(),
                Language = identityContext.Set<AccountLanguage>()
                    .Where(preference => preference.UserId == user.Id)
                    .Select(preference => preference.Language)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return accounts.ConvertAll(account => new ParticipantAccountDto(
            account.Email, account.Firstname, account.Lastname, account.Language)
        {
            AccountId = account.Id,
            CanceledEnrollmentId = canceled is not null && canceled.TryGetValue(account.Id, out var id) ? id : null
        });
    }
}
