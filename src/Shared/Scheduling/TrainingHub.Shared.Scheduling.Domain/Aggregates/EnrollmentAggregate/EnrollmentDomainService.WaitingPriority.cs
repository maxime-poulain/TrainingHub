using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

// The members who waited for one session are served first in the next one (ADR 0213). The request lives in
// one session and the seat in another, so the exchange between them is made here, in one save.
public static partial class EnrollmentDomainService
{
    /// <summary>
    /// Holds the onsite seats of a session, in the ten days before it opens to everybody, for the members who
    /// asked for one in the other sessions of the training and never got it. Nobody is served with less than
    /// twenty-four hours to answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The oldest valid request ranks a member, and one offer uses up all their requests in the training. Somebody
    /// who cannot enroll here, or who already holds a seat to answer for elsewhere, is passed over and keeps
    /// their priority.
    /// </para>
    /// <para>
    /// Another class at those hours prevents nothing here. The project owner decided on 23 December 2026 that the
    /// member still gets the offer, because they may free themselves. The overlap is checked when they accept
    /// (ENR-60). To pass such a member over instead, check it beside their eligibility below.
    /// </para>
    /// </remarks>
    /// <param name="session">The session that opens soon.</param>
    /// <param name="others">The other sessions of its training that somebody waits for, or waited for.</param>
    /// <param name="verification">Whether a member proved their address.</param>
    /// <param name="enrollments">Whether a member holds a seat or was refused in the session.</param>
    /// <param name="trainerOf">The trainer a member also is, or <see langword="null"/>.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>
    /// Success, with nothing changed when nobody was offered a seat. Each offer changes the session and every other
    /// one its member waits for, or waited for. They are saved together.
    /// </returns>
    public static async Task<Result> OfferPrioritySeatsAsync(
        TrainingSession session,
        IReadOnlyCollection<TrainingSession> others,
        IParticipantVerification verification,
        IEnrollmentRepository enrollments,
        Func<UserId, CancellationToken, Task<TrainerId?>> trainerOf,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(trainerOf);

        var offerResult = Result.Success();
        // A silence the worker has not seen yet already ended the requests made before it (WAI-16). One in this session
        // passes its member over below.
        var silences = others.SelectMany(other => other.UnansweredOffers(now)).ToArray();
        var ranking = others
            .SelectMany(other => other.PriorityRequests(now))
            .Where(request => !Array.Exists(silences, silence => silence.Ends(request.Member, request.RequestedAt)))
            .GroupBy(request => request.Member)
            .Where(requests => session.WaitingEntries.All(entry => entry.Member != requests.Key)
                               && others.All(other => !other.HoldsASeatFor(requests.Key, now)))
            .Select(requests => (Oldest: requests.MinBy(request => (request.RequestedAt, request.Position)),
                EndsAt: requests.Max(request => request.EndsAt)))
            .OrderBy(candidate => candidate.Oldest.RequestedAt)
            .ThenBy(candidate => candidate.Oldest.Position)
            .ThenBy(candidate => candidate.Oldest.Member.Value);

        foreach (var (oldest, endsAt) in ranking)
        {
            if (session.PrioritySeatsLeft(now) == 0)
            {
                break;
            }

            var eligibilityResult = await CheckEligibilityAsync(
                session, oldest.Member, await trainerOf(oldest.Member, cancellationToken), verification, enrollments, cancellationToken);
            if (!eligibilityResult.Match(() => true, _ => false))
            {
                continue;
            }

            offerResult = offerResult
                .Bind(() => session.OfferPrioritySeat(oldest.Member, oldest.RequestedAt, endsAt, now))
                .Bind(() => EndPriority(others, oldest.Member, now));
        }

        return offerResult;
    }

    /// <summary>
    /// Ends the priority a member has in the sessions of one training, because they got a seat in it or are
    /// offered one. Their place in a list still running stays (WAI-14).
    /// </summary>
    /// <param name="sessions">The sessions they wait for, or waited for.</param>
    /// <param name="member">The member.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success: nothing refuses it today.</returns>
    public static Result EndPriority(IEnumerable<TrainingSession> sessions, UserId member, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(member);

        return sessions.Aggregate(Result.Success(), (result, session) => result.Bind(() => session.SpendPriority(member, now)));
    }

    /// <summary>
    /// Ends every request a member had made in the sessions of one training when they declined a seat offered in
    /// another, or left it without an answer (WAI-16). To wait again, they join a list and are ranked by that request.
    /// A seat they can still answer for in one of these sessions stays.
    /// </summary>
    /// <param name="sessions">The other sessions they wait for, or waited for.</param>
    /// <param name="refusal">Who declined, and the instant that counts. A later request stays.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success: nothing refuses it today.</returns>
    public static Result EndRequests(IEnumerable<TrainingSession> sessions, DeclinedOffer refusal, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(refusal);

        return sessions.Aggregate(Result.Success(), (result, session) => result.Bind(() => session.EndRequest(refusal, now)));
    }

    /// <summary>
    /// Ends the request a member had in a session before they ask there again, when they left a seat without an answer
    /// in another one and no worker has seen it yet. Their new request is then new, and stays (WAI-16).
    /// </summary>
    /// <param name="session">The session they ask for.</param>
    /// <param name="others">The other sessions of its training they wait for, or waited for.</param>
    /// <param name="member">The member.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success: nothing refuses it today.</returns>
    public static Result EndRequestLeftBehind(
        TrainingSession session, IEnumerable<TrainingSession> others, UserId member, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(member);

        return others.SelectMany(other => other.UnansweredOffers(now)).Where(silence => silence.Member == member)
            .Aggregate(Result.Success(), (result, silence) => result.Bind(() => session.EndRequest(silence, now)));
    }
}
