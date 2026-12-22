using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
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
    {
        var errors = new ErrorCollection();
        AttendanceMark? mark = null;
        AttendanceMark.Parse(name).Switch(value => mark = value, errors.AddErrors);
        if (revision < 0)
        {
            errors.Add(AttendanceSheetErrorCodes.InvalidReview, "Check the mark revision.");
        }

        return errors.Match(() => Result<ReviewedMark>.Success(new ReviewedMark(mark!, revision)), Result<ReviewedMark>.Failure);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Mark;
        yield return Revision;
    }
}
