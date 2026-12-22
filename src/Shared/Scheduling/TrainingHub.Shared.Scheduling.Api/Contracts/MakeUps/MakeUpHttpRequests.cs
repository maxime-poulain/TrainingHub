using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;

/// <summary>The body of <c>POST /MakeUp</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RequestMakeUpHttpRequest
{
    /// <summary>The caller's enrollment.</summary>
    [NotEmptyIdentifier]
    public required Guid EnrollmentId { get; init; }

    /// <summary>The class they were marked absent from.</summary>
    [NotEmptyIdentifier]
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The class they would like to attend, or null to leave the choice to the trainer.</summary>
    public MakeUpClassHttpRequest? WishedClass { get; init; }
}

/// <summary>One class of another session of the same training. Also the body of <c>POST /MakeUp/{makeUpId}/proposal</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class MakeUpClassHttpRequest
{
    /// <summary>The session that gives the class.</summary>
    [NotEmptyIdentifier]
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The class.</summary>
    [NotEmptyIdentifier]
    public required Guid TrainingOccurrenceId { get; init; }
}

/// <summary>The body of <c>POST /MakeUp/{makeUpId}/confirmation</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConfirmMakeUpHttpRequest
{
    /// <summary>The start the participant was shown. A class moved since answers 409.</summary>
    public required DateTimeOffset ExpectedStart { get; init; }

    /// <summary>The seat for that class: <c>Onsite</c> or <c>Remote</c>.</summary>
    [Required]
    public required string Seat { get; init; }

    /// <summary>The reference of the travel warning, only after accepting it.</summary>
    public string? TravelAcknowledgment { get; init; }
}
