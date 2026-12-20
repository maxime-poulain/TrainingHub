using TrainingHub.Shared.Application.Accounts;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>One assessment or refusal visible to trainers.</summary>
public sealed class ParticipantHistoryEntryDto
{
    /// <summary>Current account name of the selected participant.</summary>
    public required AccountHolderName Participant { get; init; }

    /// <summary>Current account name of the author when the account still exists.</summary>
    public AccountHolderName? Author { get; init; }

    /// <summary>Current training title, if available.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>When the author saved this entry.</summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>A current exclusion, without the motive, document or private observations.</summary>
    public bool IsExclusion { get; init; }

    /// <summary>Evaluation grade out of ten, absent on a refusal.</summary>
    public int? Score { get; init; }

    /// <summary>Whether the assessment can still change.</summary>
    public required bool IsProvisional { get; init; }

    /// <summary>Evaluation comment, if supplied.</summary>
    public string? Comment { get; init; }

    /// <summary>Conduct observed during the assessed occurrence.</summary>
    public required IReadOnlyList<string> Motives { get; init; }

    /// <summary>Reason for a refusal, absent on an evaluation.</summary>
    public string? RefusalMotive { get; init; }

    /// <summary>Explanation for an unlisted refusal motive.</summary>
    public string? RefusalExplanation { get; init; }
}
