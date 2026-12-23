using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>A colleague answers one invitation for the whole selection. Past answers are retained.</summary>
public sealed class TrainerReplacement : Entity<TrainerReplacementId>
{
    private readonly List<TrainingOccurrenceId> _selection = [];

    /// <summary>The colleague asked to teach.</summary>
    public TrainerId CandidateId { get; private set; } = null!;

    /// <summary>The account that proposed the change, including an administrator.</summary>
    public UserId RequestedBy { get; private set; } = null!;

    /// <summary>Time of the proposal.</summary>
    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>A proposed alternative for a single occurrence.</summary>
    public OccurrenceSchedule? ProposedSchedule { get; private set; }

    /// <summary>The first selected start, excluded.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>When the proposal was settled.</summary>
    public DateTimeOffset? AnsweredAt { get; private set; }

    /// <summary>The colleague's answer, or why the invitation ended.</summary>
    public string Outcome { get; private set; } = Pending;

    /// <summary>Awaiting an answer.</summary>
    public const string Pending = "Pending";

    /// <summary>The colleague took over all selected occurrences.</summary>
    public const string Accepted = "Accepted";

    /// <summary>All occurrences covered by the same answer.</summary>
    public IReadOnlyCollection<TrainingOccurrenceId> Selection => _selection.AsReadOnly();

    private TrainerReplacement(TrainerReplacementId id) : base(id)
    {
    }

    /// <summary>Create one invitation closing at the earliest applicable start.</summary>
    internal static TrainerReplacement Invite(TrainerId candidateId, UserId requestedBy,
        IReadOnlyCollection<TrainingOccurrence> occurrences, DateTimeOffset now, OccurrenceSchedule? schedule)
    {
        var proposal = new TrainerReplacement(TrainerReplacementId.Generate())
        {
            CandidateId = candidateId,
            RequestedBy = requestedBy,
            RequestedAt = now,
            ProposedSchedule = schedule,
            ExpiresAt = occurrences.Min(item => item.PostponedAt is not null || item.FirstStart <= now || schedule?.StartsAt < item.FirstStart
                ? schedule!.StartsAt
                : item.FirstStart)
        };
        proposal._selection.AddRange(occurrences.Select(item => item.Id));
        return proposal;
    }

    /// <summary>Whether the colleague may still answer. The deadline ends that right before the worker records it.</summary>
    internal bool AwaitsAnAnswer(DateTimeOffset now) => Outcome == Pending && ExpiresAt > now;

    /// <summary>Keep the outcome with its resolution time.</summary>
    internal void Finish(ReplacementOutcome outcome, DateTimeOffset now)
    {
        Outcome = outcome.Name;
        AnsweredAt = now;
    }
}
