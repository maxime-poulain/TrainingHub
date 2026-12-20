namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>One retained history entry visible to trainers.</summary>
public sealed class ParticipantHistoryEntryHttpResponse
{
    /// <summary>Current first name of the participant.</summary>
    public required string ParticipantFirstname { get; init; }

    /// <summary>Current last name of the participant.</summary>
    public required string ParticipantLastname { get; init; }

    /// <summary>First name on the author’s account, if available.</summary>
    public string? TrainerFirstname { get; init; }

    /// <summary>Last name on the author’s account, if available.</summary>
    public string? TrainerLastname { get; init; }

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

    /// <summary>The trainer's motive for refusing the enrollment, absent on evaluations.</summary>
    public string? RefusalMotive { get; init; }

    /// <summary>The explanation for an unlisted refusal motive.</summary>
    public string? RefusalExplanation { get; init; }
}
