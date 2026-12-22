using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>What staff attest about handing over an exclusion: the meeting, the refusal to sign or the signature.</summary>
public sealed class HandoverStep : ValueObject
{
    /// <summary>The decision was handed over at a meeting in person.</summary>
    public static readonly HandoverStep InPerson = new("InPerson");

    /// <summary>The decision was handed over at a video meeting.</summary>
    public static readonly HandoverStep Video = new("Video");

    /// <summary>The participant refused to sign.</summary>
    public static readonly HandoverStep Refused = new("Refused");

    /// <summary>The participant signed by hand.</summary>
    public static readonly HandoverStep Handwritten = new("Handwritten");

    /// <summary>The participant signed electronically.</summary>
    public static readonly HandoverStep Electronic = new("Electronic");

    private static readonly HandoverStep[] All = [InPerson, Video, Refused, Handwritten, Electronic];

    /// <summary>The name of the step.</summary>
    public string Name { get; }

    /// <summary>Whether this step is the meeting that starts the signing period.</summary>
    public bool IsMeeting => this == InPerson || this == Video;

    /// <summary>Whether this step is a signature.</summary>
    public bool IsSignature => this == Handwritten || this == Electronic;

    private HandoverStep(string name) => Name = name;

    /// <summary>Reads the step staff attest.</summary>
    /// <param name="name">The name they sent.</param>
    /// <returns>The step, or a refusal when no step answers to that name.</returns>
    public static Result<HandoverStep> Create(string name)
    {
        var step = Array.Find(All, candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return step is null
            ? Result<HandoverStep>.Failure(EnrollmentErrorCodes.InvalidDocument,
                "Record InPerson, Video, Refused, Handwritten or Electronic.")
            : Result<HandoverStep>.Success(step);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
