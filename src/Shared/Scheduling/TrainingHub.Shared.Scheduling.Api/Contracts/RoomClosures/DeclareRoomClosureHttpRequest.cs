using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.RoomClosures;

/// <summary>The body of <c>POST /Administration/room-closures</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class DeclareRoomClosureHttpRequest
{
    /// <summary>The codes of the rooms, between 1 and 50. A site is closed by naming all of its rooms.</summary>
    [Required]
    public required IReadOnlyList<string> Rooms { get; init; }

    /// <summary>The first closed day, in Brussels.</summary>
    [Required]
    public DateOnly? FirstDay { get; init; }

    /// <summary>The last closed day, in Brussels. The same day closes the rooms for one day.</summary>
    [Required]
    public DateOnly? LastDay { get; init; }

    /// <summary>Why, in at most 500 characters. Only the administration reads it.</summary>
    [Required]
    public required string Reason { get; init; }
}
