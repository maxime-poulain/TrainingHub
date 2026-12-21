using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What keeps the title on an enrollment the one its participant enrolled under.
/// </summary>
/// <remarks>
/// An enrollment keeps the title its training carried when the seat was taken, and its participant
/// reads it beside the present one (ADR 0185). Three things would undo that and still compile: a
/// second writer, which would make the kept title follow the Catalog as the live read of ADR 0128
/// did; a stack that enrolls around the step taking the title, which would keep none; and a second
/// reader, which would show a trainer or an administrator a title only the participant agreed to.
/// </remarks>
public sealed class AgreedTitleRules
{
    /// <summary>
    /// The title an enrollment keeps is taken once, when the seat is, and read by its participant
    /// alone.
    /// </summary>
    /// <remarks>
    /// Read off the compiled bodies (<see cref="CompiledCalls"/>) and the public properties of the
    /// backend. <see cref="AgreedTitleFactory"/> alone makes an <see cref="AgreedTitle"/>, from the
    /// Catalog's answer. The step both stacks enroll through,
    /// <see cref="EnrollmentChange.EnrollAsync"/>, alone calls it, and every enrolling use case goes
    /// through that step. <c>Enrollment.Start</c> alone sets it on the aggregate. And the property
    /// is carried, under its name, by the enrollment, its DTO and the member's own contract, and by
    /// no other type.
    /// <para>
    /// The mapping that reads a stored title back names <see cref="AgreedTitle.Create"/> inside an
    /// expression tree, which is no call in a compiled body, so it is not a caller here.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0185",
        "an enrollment keeps the title its training carried when the seat was taken, and its participant reads it beside the title the Catalog states now")]
    public void TheTitleAnEnrollmentKeeps_IsTakenOnce_WhenTheSeatIs()
    {
        var factory = typeof(AgreedTitleFactory).FullName;
        var step = $"{typeof(EnrollmentChange).FullName}.{nameof(EnrollmentChange.EnrollAsync)}";
        var start = $"{typeof(Enrollment).FullName}.Start";
        string[] enrollingUseCases =
        [
            $"{typeof(EnrollmentApplicationService).FullName}.{nameof(EnrollmentApplicationService.EnrollAsync)}",
            $"{typeof(EnrollmentApplicationService).FullName}.{nameof(EnrollmentApplicationService.EnrollFromOfferAsync)}",
            $"{typeof(EnrollInTrainingSessionCommandHandler).FullName}.{nameof(EnrollInTrainingSessionCommandHandler.Handle)}"
        ];
        Type[] readers = [typeof(Enrollment), typeof(EnrollmentDto), typeof(EnrollmentHttpResponse)];

        var made = CallersOf(nameof(AgreedTitle), nameof(AgreedTitle.Create))
            .Selected($"caller of {nameof(AgreedTitle)}.{nameof(AgreedTitle.Create)}");
        var taken = CallersOf(nameof(AgreedTitleFactory), nameof(AgreedTitleFactory.FromTheTrainingAsync))
            .Selected($"caller of {nameof(AgreedTitleFactory)}.{nameof(AgreedTitleFactory.FromTheTrainingAsync)}");
        var enrolled = CallersOf(nameof(EnrollmentChange), nameof(EnrollmentChange.EnrollAsync))
            .Selected($"caller of {nameof(EnrollmentChange)}.{nameof(EnrollmentChange.EnrollAsync)}");
        var set = CallersOf(nameof(Enrollment), $"set_{nameof(Enrollment.AgreedTitle)}")
            .Selected($"writer of {nameof(Enrollment)}.{nameof(Enrollment.AgreedTitle)}");
        var carriers = Solution.Backend.DeclaredTypes()
            .Where(type => type.GetProperties().Any(property => property.Name == nameof(Enrollment.AgreedTitle)))
            .Selected($"type carrying a property named {nameof(Enrollment.AgreedTitle)}");

        var madeElsewhere = made
            .Where(caller => !caller.StartsWith($"{factory}.", StringComparison.Ordinal))
            .Select(caller =>
                $"{caller} makes the title an enrollment keeps. Only {nameof(AgreedTitleFactory)} makes one, " +
                "from what the Catalog states when a seat is taken (ADR 0185)");

        var takenOutsideTheStep = taken
            .Except([step])
            .Select(caller =>
                $"{caller} takes a training's title for an enrollment outside {step}. A title taken again " +
                "would follow the Catalog, and the participant would lose the one they enrolled under (ADR 0185)");

        var stepWithoutIt = new[] { step }
            .Except(taken)
            .Select(_ =>
                $"{step} takes a seat without the title its training carries, so no enrollment would keep " +
                "one (ADR 0185)");

        var enrolledAroundTheStep = enrollingUseCases
            .Except(enrolled)
            .Select(useCase =>
                $"{useCase} enrolls without going through {step}, where the title is taken, so one stack " +
                "would keep it and the other would not (ADR 0185)");

        var setElsewhere = set
            .Except([start])
            .Select(caller =>
                $"{caller} sets the title an enrollment keeps. It is set once, by {start}, and no behavior " +
                "changes it afterward (ADR 0185)");

        var neverSet = new[] { start }
            .Except(set)
            .Select(_ => $"{start} does not set the title an enrollment keeps, so nothing does (ADR 0185)");

        var carriedElsewhere = carriers
            .Except(readers)
            .Select(type =>
                $"{type.FullName} carries {nameof(Enrollment.AgreedTitle)}. Only its participant reads the " +
                "title an enrollment keeps, on their own enrollment, and every other read names the " +
                "training as the Catalog does now (ADR 0185)");

        var notCarried = readers
            .Except(carriers)
            .Select(type =>
                $"{type.FullName} does not carry {nameof(Enrollment.AgreedTitle)}, so the participant would " +
                "not read the title they enrolled under (ADR 0185)");

        madeElsewhere
            .Concat(takenOutsideTheStep)
            .Concat(stepWithoutIt)
            .Concat(enrolledAroundTheStep)
            .Concat(setElsewhere)
            .Concat(neverSet)
            .Concat(carriedElsewhere)
            .Concat(notCarried)
            .ShouldHold();
    }

    // Who calls the named member, as "Owner.Method", read off the compiled bodies of the backend.
    private static IEnumerable<string> CallersOf(string type, string member)
        => CompiledCalls.To(Solution.Backend, type, member).Select(caller => $"{caller.Owner}.{caller.Name}");
}
