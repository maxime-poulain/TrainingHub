namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>Who may answer a request about teaching a class (ADR 0212).</summary>
public static class ReplacementConsent
{
    /// <summary>
    /// The colleague invited answers for themselves. A class asked back is given by the colleague who
    /// agreed to teach it, and nobody else answers for them.
    /// </summary>
    /// <param name="session">The session that holds the request.</param>
    /// <param name="request">The request to answer.</param>
    /// <returns>
    /// The trainer whose answer counts, or <see langword="null"/> when a version before ADR 0212 let the
    /// session's trainer invite themselves to a class their colleague teaches.
    /// </returns>
    public static TrainerId? AnsweredBy(TrainingSession session, TrainerReplacement request)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);

        if (request.CandidateId != session.TrainerId || ColleagueTeaching(session, request) is not { } colleague)
        {
            return request.CandidateId;
        }

        return request.Outcome == TrainerReplacement.Pending ? null : colleague;
    }

    /// <summary>The colleague who holds a class of the request, if one does.</summary>
    internal static TrainerId? ColleagueTeaching(TrainingSession session, TrainerReplacement request)
        => session.Occurrences.FirstOrDefault(item => item.ReplacementTrainerId is not null && request.Selection.Contains(item.Id))
            ?.ReplacementTrainerId;
}
