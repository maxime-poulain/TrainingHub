using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// One practical arrangement a participant may ask for in order to attend.
/// </summary>
/// <remarks>
/// A closed set, and never a sentence: it names what the organizer has to arrange, not why
/// somebody needs it, so nobody is ever asked for a diagnosis or can type one (ADR 0202).
/// </remarks>
public sealed class AccommodationNeed : ValueObject
{
    /// <summary>A way in and a room reached without a step.</summary>
    public static readonly AccommodationNeed StepFreeAccess = new("StepFreeAccess");

    /// <summary>A seat or a place at the table that suits the participant.</summary>
    public static readonly AccommodationNeed AdaptedSeating = new("AdaptedSeating");

    /// <summary>Captions, or written support for what is said.</summary>
    public static readonly AccommodationNeed CaptionsOrWrittenSupport = new("CaptionsOrWrittenSupport");

    /// <summary>Documents and slides in large print.</summary>
    public static readonly AccommodationNeed LargePrint = new("LargePrint");

    /// <summary>More breaks than the class plans.</summary>
    public static readonly AccommodationNeed ExtraBreaks = new("ExtraBreaks");

    private static readonly AccommodationNeed[] Offered =
        [StepFreeAccess, AdaptedSeating, CaptionsOrWrittenSupport, LargePrint, ExtraBreaks];

    /// <summary>Every need a participant may choose, in the order they are offered.</summary>
    public static IReadOnlyList<AccommodationNeed> All => Offered.AsReadOnly();

    /// <summary>The word the need is stored and published as.</summary>
    public string Name { get; private init; }

    private AccommodationNeed(string name) => Name = name;

    /// <summary>
    /// Recognizes one of the needs offered. A refusal never repeats what was sent, because a
    /// sentence sent in its place could say something about somebody's health.
    /// </summary>
    /// <param name="name">The need, by name.</param>
    /// <returns>The need, or a refusal when it is not one of those offered.</returns>
    public static Result<AccommodationNeed> Create(string? name)
        => Array.Find(Offered, need => need.Name == name) is { } known
            ? Result<AccommodationNeed>.Success(known)
            : Result<AccommodationNeed>.Failure(EnrollmentErrorCodes.UnknownAccommodationNeed,
                "Choose your needs from the list offered.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }
}
