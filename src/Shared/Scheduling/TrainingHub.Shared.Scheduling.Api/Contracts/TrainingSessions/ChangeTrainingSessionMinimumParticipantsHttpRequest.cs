using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>PUT /TrainingSession/{trainingSessionId}/minimum-participants</c>.
/// </summary>
/// <remarks>
/// Nullable so that a missing number is refused by <c>[Required]</c> rather than read as zero;
/// whether the number is one the session can hold is the domain's to say.
/// </remarks>
public sealed class ChangeTrainingSessionMinimumParticipantsHttpRequest
{
    /// <summary>The number of participants below which the session is not worth delivering.</summary>
    [Required]
    public int? MinimumParticipants { get; init; }
}
