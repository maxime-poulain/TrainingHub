using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Reads only the caller's own requests, and judges every exclusive deadline at the instant of the read.</summary>
/// <remarks>
/// The database finds the sessions where this member waits, one or a handful, and what their request is worth is
/// decided here. It depends on when the session began, which reads the history of its moves, and on a seat the member
/// left without an answer in another session, which the worker may not have seen yet (ADR 0213).
/// </remarks>
public sealed class WaitingEntryQuery(SchedulingDbContext schedulingDbContext) : IWaitingEntryQuery
{
    /// <inheritdoc />
    public async Task<WaitingEntryDto?> GetAsync(
        Guid trainingSessionId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var id = TrainingSessionId.Create(trainingSessionId);
        var member = UserId.Create(memberId);
        var sessions = await WaitedForBy(member)
            .Where(session => schedulingDbContext.TrainingSessions.Any(same => same.Id == id && same.TrainingId == session.TrainingId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return sessions.Find(session => session.Id == id) is { } waitedFor
               && StandingOf(waitedFor, member, SilentUntil(sessions, member, now), now) is { } standing
            ? DtoOf(waitedFor, standing, now)
            : null;
    }

    /// <inheritdoc />
    public async Task<WaitingListDto> GetWaitingListAsync(
        Guid trainingSessionId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var id = TrainingSessionId.Create(trainingSessionId);
        var entry = await GetAsync(trainingSessionId, memberId, now, cancellationToken).ConfigureAwait(false);
        // A draft is nobody's business but its trainer's: it reads as a session that does not exist.
        var offer = await schedulingDbContext.TrainingSessions.AsNoTracking()
            .Where(session => session.Id == id && session.Status != TrainingSessionStatus.Draft && session.EnrollmentPeriod != null)
            .Select(session => new
            {
                TakesNewcomers = session.Status == TrainingSessionStatus.Published && !session.KeptForItsParticipants,
                session.EnrollmentPeriod!.OpensAt,
                session.EnrollmentPeriod.ClosesAt
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return new WaitingListDto(entry, offer switch
        {
            null => null,
            _ when !offer.TakesNewcomers || offer.ClosesAt <= now
                => new Error(TrainingSessionErrorCodes.EnrollmentClosed, "Enrollment has closed."),
            _ when offer.OpensAt > now => new Error(TrainingSessionErrorCodes.EnrollmentNotOpen, "Enrollment has not opened yet."),
            _ => null
        });
    }

    /// <inheritdoc />
    public async Task<WaitingPriorityDto?> GetPriorityAsync(
        Guid trainingId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var training = TrainingId.Create(trainingId);
        var member = UserId.Create(memberId);
        var sessions = await WaitedForBy(member)
            .Where(session => session.TrainingId == training)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var silentUntil = SilentUntil(sessions, member, now);
        // A seat to answer for comes first, whatever offered it. A request already used gives nothing any more.
        return sessions
            .Select(session => (Session: session, Standing: StandingOf(session, member, silentUntil, now)))
            .Where(item => item.Standing is not null
                           && (item.Standing.ExpiresAt is not null || item.Standing.Entry is { RequestedAt: not null, PrioritySpent: false }))
            .OrderBy(item => item.Standing!.ExpiresAt is null)
            .ThenBy(item => item.Standing!.Entry.RequestedAt)
            .ThenBy(item => item.Standing!.Entry.Position)
            .Select(item => new WaitingPriorityDto(item.Session.Id.Value, item.Standing!.Entry.Id.Value,
                item.Standing.ExpiresAt, item.Standing.PriorityUntil))
            .FirstOrDefault();
    }

    private IQueryable<TrainingSession> WaitedForBy(UserId member)
        => schedulingDbContext.TrainingSessions.AsNoTracking()
            .Where(session => session.WaitingEntries.Any(entry => entry.Member == member));

    // The last deadline they let pass on an onsite seat, while the worker has not removed that offer. The close and the
    // first class end an offer without its member, and a remote one held no seat of the room (WAI-16).
    private static DateTimeOffset? SilentUntil(IEnumerable<TrainingSession> sessions, UserId member, DateTimeOffset now)
        => sessions
            .Select(session => (Session: session, Offer: session.WaitingEntries.Single(entry => entry.Member == member)))
            .Where(item => item.Offer.ExpiresAt is { } deadline && deadline <= now
                           && deadline != item.Session.EnrollmentPeriod?.ClosesAt && !HasBegun(item.Session, deadline.AddTicks(-1))
                           && !item.Session.LateApprovals.Any(approval => approval.OfferId == item.Offer.Id && approval.Seat == DeliveryChoice.Remote))
            .Max(item => item.Offer.ExpiresAt);

    private static bool HasBegun(TrainingSession session, DateTimeOffset now)
        => session.Occurrences.Any(day => !day.NeedsReplacement && day.FirstStart <= now);

    // What a request is worth now, whether or not the worker has brought the lists up to date.
    private static Standing? StandingOf(TrainingSession session, UserId member, DateTimeOffset? silentUntil, DateTimeOffset now)
    {
        var entry = session.WaitingEntries.Single(item => item.Member == member);
        if (session.EnrollmentPeriod is not { } period)
        {
            return null;
        }

        // An offer cut short at the close, or by the first class, keeps its priority, not its deadline (WAI-07).
        var over = session.Status != TrainingSessionStatus.Published || session.KeptForItsParticipants || HasBegun(session, now);
        var cutShort = over || (entry.ExpiresAt == period.ClosesAt && period.HasClosedAt(now));
        var live = cutShort ? null : entry.ExpiresAt;
        // A silence elsewhere ended the request, and leaves a seat still to be answered here (WAI-16).
        var asks = entry.RequestedAt is { } requestedAt && !(requestedAt < silentUntil);
        if (live <= now || (live is null && !asks))
        {
            return null;
        }

        var end = entry.PriorityEndsAt ?? session.WaitingPriorityEndsAt;
        if (!over)
        {
            // While every class awaits a date the session never begins, and a request still ends (WAI-14).
            return live is not null || end > now ? new Standing(entry, live, null) : null;
        }

        return !entry.PrioritySpent && end > now ? new Standing(entry, null, end) : null;
    }

    private static WaitingEntryDto DtoOf(TrainingSession session, Standing standing, DateTimeOffset now)
    {
        var approval = session.LateApprovals.SingleOrDefault(item => item.OfferId == standing.Entry.Id);

        return new WaitingEntryDto
        {
            Id = standing.Entry.Id.Value,
            TrainingId = session.TrainingId.Value,
            ExpiresAt = standing.ExpiresAt,
            LateInvitation = approval is not null && standing.PriorityUntil is null,
            Remote = approval?.Seat == DeliveryChoice.Remote,
            OpensToEverybodyAt = standing.ExpiresAt is not null && session.EnrollmentPeriod!.OpensAt > now ? session.EnrollmentPeriod.OpensAt : null,
            PriorityUntil = standing.PriorityUntil,
            VenueName = session.Delivery?.Location?.VenueName?.Value,
            City = session.Delivery?.Location?.Address.City,
            AmountIncludingVat = session.Price!.AmountIncludingVat,
            Occurrences =
            [
                .. session.Occurrences.OrderBy(day => day.Schedule.StartsAt).Select(day => new SessionOccurrenceDto
                {
                    StartsAt = day.Schedule.StartsAt,
                    EndsAt = day.Schedule.EndsAt,
                    Postponed = day.AwaitsNewDate,
                    MovedToCity = day.ReplacementVenue?.Location.Address.City,
                    MovedToVenue = day.ReplacementVenue?.Location.VenueName?.Value
                })
            ]
        };
    }

    // The entry, the deadline still to be answered, and the end of a priority whose session is over.
    private sealed record Standing(WaitingEntry Entry, DateTimeOffset? ExpiresAt, DateTimeOffset? PriorityUntil);
}
