using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>ParticipationBreaks</c> column: the breaks a participant asked for, oldest first, written
/// as one JSON document and rebuilt through the domain's factories (ADR 0115, ADR 0199).
/// </summary>
internal static class ParticipationBreaksDocument
{
    private const string Column = "ParticipationBreaks";

    /// <summary>
    /// Writes the breaks as the document their column holds.
    /// </summary>
    public static string Write(List<ParticipationBreak> breaks)
        => StoredDocument.Write(breaks.ConvertAll(taken => new StoredBreak(
            [.. taken.Occurrences.Select(StoredOccurrence.From)],
            StoredOccurrence.From(taken.ReturnOccurrence),
            taken.RequestedAt,
            taken.Decision is { } decision ? new StoredDecision(decision.DecidedBy.Value, decision.DecidedAt, decision.Approved) : null,
            taken.EndedAt,
            [.. taken.RestoredOccurrences.Select(occurrence => occurrence.Value)])));

    /// <summary>
    /// Rebuilds the breaks from their document.
    /// </summary>
    public static List<ParticipationBreak> Read(string json)
        => StoredDocument.Read<List<StoredBreak>>(json, Column).ConvertAll(stored => StoredValue.Read(ParticipationBreak.Create(
            [.. stored.Occurrences.Select(occurrence => occurrence.ToOccurrence())],
            stored.ReturnOccurrence.ToOccurrence(),
            stored.RequestedAt,
            stored.Decision is { } decision
                ? StoredValue.Read(BreakDecision.Create(
                    TrainerId.Create(decision.DecidedBy), stored.RequestedAt, decision.DecidedAt, decision.Approved), Column)
                : null,
            stored.EndedAt,
            [.. stored.RestoredOccurrences.Select(TrainingOccurrenceId.Create)]), Column));

    private sealed record StoredBreak(
        List<StoredOccurrence> Occurrences,
        StoredOccurrence ReturnOccurrence,
        DateTimeOffset RequestedAt,
        StoredDecision? Decision,
        DateTimeOffset? EndedAt,
        List<Guid> RestoredOccurrences);

    private sealed record StoredDecision(Guid DecidedBy, DateTimeOffset DecidedAt, bool Approved);

    private sealed record StoredOccurrence(Guid TrainingOccurrenceId, DateTimeOffset StartsAt)
    {
        public static StoredOccurrence From(BreakOccurrence occurrence)
            => new(occurrence.TrainingOccurrenceId.Value, occurrence.StartsAt);

        public BreakOccurrence ToOccurrence()
            => StoredValue.Read(BreakOccurrence.Create(
                Domain.Aggregates.TrainingSessionAggregate.TrainingOccurrenceId.Create(TrainingOccurrenceId), StartsAt), Column);
    }
}
