using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>The seriousness of an individual reprimand.</summary>
public sealed class ReprimandSeverity : ValueObject
{
    /// <summary>A minor incident.</summary>
    public static readonly ReprimandSeverity Minor = new("Minor");

    /// <summary>A serious incident short of an immediate exclusion.</summary>
    public static readonly ReprimandSeverity Serious = new("Serious");

    /// <summary>The severity recorded for this incident.</summary>
    public string Name { get; private init; }

    private ReprimandSeverity(string name) => Name = name;

    /// <summary>Recognize only the two grades of reprimand.</summary>
    public static Result<ReprimandSeverity> Create(string? value) => value switch
    {
        "Minor" => Result<ReprimandSeverity>.Success(Minor),
        "Serious" => Result<ReprimandSeverity>.Success(Serious),
        _ => Result<ReprimandSeverity>.Failure(EnrollmentErrorCodes.InvalidReprimandSeverity,
            "Choose a minor or serious reprimand.")
    };

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }
}
