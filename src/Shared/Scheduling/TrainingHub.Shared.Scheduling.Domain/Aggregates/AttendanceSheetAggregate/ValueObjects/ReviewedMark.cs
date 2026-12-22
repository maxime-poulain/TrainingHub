using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>The displayed mark and its position in the correction history, including a return to the same mark.</summary>
public sealed class ReviewedMark : ValueObject
{
    /// <summary>The value displayed to the administrator.</summary>
    public AttendanceMark Mark { get; }

    /// <summary>Corrections already visible when the administrator read this mark.</summary>
    public int Revision { get; }

    private ReviewedMark(AttendanceMark mark, int revision)
    {
        Mark = mark;
        Revision = revision;
    }

    /// <summary>Read the expected evidence, including a missing mark.</summary>
    public static Result<ReviewedMark> Create(string name, int revision)
        => AttendanceMark.Parse(name).Bind(mark => revision < 0
            ? Result<ReviewedMark>.Failure(AttendanceSheetErrorCodes.InvalidReview, "Check the mark revision.")
            : Result<ReviewedMark>.Success(new ReviewedMark(mark, revision)));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Mark;
        yield return Revision;
    }
}
