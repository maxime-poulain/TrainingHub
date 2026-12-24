namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>Whether a search for a colleague holds a session as it stands (SES-35).</summary>
/// <remarks>
/// The one definition of the rule. The session asks it before a change, and both stacks ask it to tell its
/// trainer beforehand what the session would refuse. It takes the parts of the session it needs, so a query
/// can read those alone.
/// </remarks>
public static class ReplacementHold
{
    /// <summary>
    /// A request holds the session while it awaits an answer. So does a class a colleague teaches, or one they
    /// lost and nobody took over since: it is in no calendar. So does an absence whose class lost its date, whose
    /// start passed without a trainer, or that no colleague was ever asked to cover.
    /// A class whose request was declined, expired or could not be taken up holds nothing.
    /// </summary>
    /// <param name="trainerId">The session's trainer.</param>
    /// <param name="occurrences">Every occurrence of the session.</param>
    /// <param name="replacements">Every request the session ever made.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Whether the session is held.</returns>
    public static bool Holds(TrainerId trainerId, IReadOnlyCollection<TrainingOccurrence> occurrences,
        IReadOnlyCollection<TrainerReplacement> replacements, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(trainerId);
        ArgumentNullException.ThrowIfNull(occurrences);
        ArgumentNullException.ThrowIfNull(replacements);

        return replacements.Any(request => request.AwaitsAnAnswer(now))
            || occurrences.Any(occurrence => occurrence.ReplacementTrainerId is not null
                || (occurrence.NeedsReplacement
                    && (occurrence.AwaitsNewDate || occurrence.FirstStart <= now
                        || WasLastGivenToAColleague(trainerId, occurrence, replacements)
                        || !replacements.Any(request => request.Selection.Contains(occurrence.Id)))));
    }

    // Only a request that moved the class says whose it was. One refused, late or withdrawn changed nothing.
    private static bool WasLastGivenToAColleague(
        TrainerId trainerId, TrainingOccurrence occurrence, IReadOnlyCollection<TrainerReplacement> replacements)
        => replacements.Where(request => request.MovedItsClasses && request.Selection.Contains(occurrence.Id))
            .OrderBy(request => request.AnsweredAt).LastOrDefault() is { } last && last.CandidateId != trainerId;
}
