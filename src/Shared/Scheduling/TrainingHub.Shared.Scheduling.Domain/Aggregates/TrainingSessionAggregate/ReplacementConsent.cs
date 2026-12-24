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
    /// The trainer whose answer counts, or <see langword="null"/> for an invitation to a class a colleague
    /// already holds. Only a version before ADR 0212 or ADR 0214 could send one.
    /// </returns>
    public static TrainerId? AnsweredBy(TrainingSession session, TrainerReplacement request)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);

        if (ColleagueTeaching(session, request) is not { } colleague)
        {
            return request.CandidateId;
        }

        if (request.Outcome == TrainerReplacement.Pending)
        {
            return null;
        }

        return request.CandidateId == session.TrainerId ? colleague : request.CandidateId;
    }

    /// <summary>The colleague who holds a class of the request, if one does.</summary>
    internal static TrainerId? ColleagueTeaching(TrainingSession session, TrainerReplacement request)
        => session.Occurrences.FirstOrDefault(item => item.ReplacementTrainerId is not null && request.Selection.Contains(item.Id))
            ?.ReplacementTrainerId;
}
