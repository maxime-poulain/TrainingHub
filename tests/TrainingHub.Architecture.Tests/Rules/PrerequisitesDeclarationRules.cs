using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What keeps a declaration about the prerequisites the participant's own statement.
/// </summary>
/// <remarks>
/// A member confirms the prerequisites they read, and their enrollment keeps that text and that
/// instant (ADR 0203). What would undo it and still compile: a declaration made without a
/// confirmation, a second writer, a stack that takes a seat around the step asking for it, a reader
/// other than the participant, and two contexts that disagree on how long the text may be.
/// </remarks>
public sealed class PrerequisitesDeclarationRules
{
    private const string Decision =
        "a member confirms the prerequisites their training states before they take a seat, and their enrollment keeps the text they confirmed";

    /// <summary>
    /// A declaration comes from a member's confirmation alone, and is set when the seat is taken.
    /// </summary>
    /// <remarks>
    /// Read off the compiled bodies (<see cref="CompiledCalls"/>). <c>StatedPrerequisites.Confirm</c>
    /// alone makes a declaration and <see cref="EnrollmentDomainService.EnrollAsync"/> alone calls
    /// it. <c>Enrollment.Start</c> sets the declaration and <c>Enrollment.UnlinkExpiredParticipant</c>
    /// clears it. The mapping that reads a stored declaration back names the factory inside an
    /// expression tree, which is no call in a compiled body.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0203", Decision)]
    public void OnlyTheMembersConfirmation_MakesADeclaration()
    {
        var confirm = $"{typeof(StatedPrerequisites).FullName}.{nameof(StatedPrerequisites.Confirm)}";
        var enroll = $"{typeof(EnrollmentDomainService).FullName}.{nameof(EnrollmentDomainService.EnrollAsync)}";
        string[] writers =
        [
            $"{typeof(Enrollment).FullName}.Start",
            $"{typeof(Enrollment).FullName}.{nameof(Enrollment.UnlinkExpiredParticipant)}"
        ];

        var made = CallersOf(nameof(PrerequisitesDeclaration), nameof(PrerequisitesDeclaration.Create))
            .Selected($"caller of {nameof(PrerequisitesDeclaration)}.{nameof(PrerequisitesDeclaration.Create)}");
        var confirmed = CallersOf(nameof(StatedPrerequisites), nameof(StatedPrerequisites.Confirm))
            .Selected($"caller of {nameof(StatedPrerequisites)}.{nameof(StatedPrerequisites.Confirm)}");
        var set = CallersOf(nameof(Enrollment), $"set_{nameof(Enrollment.PrerequisitesDeclaration)}")
            .Selected($"writer of {nameof(Enrollment)}.{nameof(Enrollment.PrerequisitesDeclaration)}");

        made.Except([confirm])
            .Select(caller =>
                $"{caller} makes a declaration without {confirm}, so an enrollment could keep a statement its " +
                "participant never made (ADR 0203)")
            .Concat(confirmed.Except([enroll]).Select(caller =>
                $"{caller} confirms prerequisites outside {enroll}, where every seat is taken (ADR 0203)"))
            .Concat(set.Except(writers).Select(caller =>
                $"{caller} changes the declaration an enrollment keeps. It is set when the seat is taken and " +
                "cleared when its participant is unlinked, and nothing else rewrites it (ADR 0203)"))
            .Concat(writers.Except(set).Select(writer =>
                $"{writer} does not write the declaration an enrollment keeps (ADR 0203)"))
            .ShouldHold();
    }

    /// <summary>
    /// Every use case that takes a seat asks the Catalog for the prerequisites in the step both
    /// stacks share.
    /// </summary>
    /// <remarks>
    /// The domain service accepts a training without prerequisites, so a use case that left them out
    /// would compile and ask nothing. <see cref="EnrollmentChange.EnrollAsync"/> alone calls the
    /// domain service, it reads the prerequisites, and every enrolling use case goes through it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0203", Decision)]
    public void EveryUseCaseThatTakesASeat_AsksForThePrerequisites()
    {
        var step = $"{typeof(EnrollmentChange).FullName}.{nameof(EnrollmentChange.EnrollAsync)}";
        string[] useCases =
        [
            $"{typeof(EnrollmentApplicationService).FullName}.{nameof(EnrollmentApplicationService.EnrollAsync)}",
            $"{typeof(EnrollmentApplicationService).FullName}.{nameof(EnrollmentApplicationService.EnrollFromOfferAsync)}",
            $"{typeof(EnrollInTrainingSessionCommandHandler).FullName}.{nameof(EnrollInTrainingSessionCommandHandler.Handle)}"
        ];

        var seated = CallersOf(nameof(EnrollmentDomainService), nameof(EnrollmentDomainService.EnrollAsync))
            .Selected($"caller of {nameof(EnrollmentDomainService)}.{nameof(EnrollmentDomainService.EnrollAsync)}");
        var asked = CallersOf(nameof(StatedPrerequisitesFactory), nameof(StatedPrerequisitesFactory.FromTheTrainingAsync))
            .Selected($"caller of {nameof(StatedPrerequisitesFactory)}.{nameof(StatedPrerequisitesFactory.FromTheTrainingAsync)}");
        var enrolled = CallersOf(nameof(EnrollmentChange), nameof(EnrollmentChange.EnrollAsync))
            .Selected($"caller of {nameof(EnrollmentChange)}.{nameof(EnrollmentChange.EnrollAsync)}");

        seated.Except([step])
            .Select(caller =>
                $"{caller} takes a seat outside {step}, where the prerequisites are read, so nothing would be " +
                "asked on that path (ADR 0203)")
            .Concat(new[] { step }.Except(asked).Select(_ =>
                $"{step} takes a seat without reading the prerequisites of the training (ADR 0203)"))
            .Concat(useCases.Except(enrolled).Select(useCase =>
                $"{useCase} enrolls without going through {step}, so one stack would ask for the declaration " +
                "and the other would not (ADR 0203)"))
            .ShouldHold();
    }

    /// <summary>
    /// The declaration is read by its participant alone, on their own enrollment.
    /// </summary>
    [Fact]
    [ArchitectureRule("0203", Decision)]
    public void OnlyTheParticipantsOwnRead_CarriesTheDeclaration()
    {
        string[] names = [nameof(Enrollment.PrerequisitesDeclaration), nameof(EnrollmentDto.ConfirmedPrerequisites)];
        Type[] readers = [typeof(Enrollment), typeof(EnrollmentDto), typeof(EnrollmentHttpResponse)];

        var carriers = Solution.Backend.DeclaredTypes()
            .Where(type => type.GetProperties().Any(property => names.Contains(property.Name)))
            .Selected("type carrying a declaration about the prerequisites");

        carriers.Except(readers)
            .Select(type =>
                $"{type.FullName} carries what a participant declared about the prerequisites. Only they read " +
                "it, on their own enrollment (ADR 0203)")
            .Concat(readers.Except(carriers).Select(type =>
                $"{type.FullName} does not carry the declaration, so its participant could not read it back (ADR 0203)"))
            .ShouldHold();
    }

    /// <summary>
    /// The Catalog and Scheduling bound the text alike, so no stated text is skipped in silence.
    /// </summary>
    [Fact]
    [ArchitectureRule("0203", Decision)]
    public void TheTwoContexts_AgreeOnTheLongestPrerequisites()
    {
        static bool CatalogAccepts(int length)
            => TrainingPrerequisites.Create(new string('a', length)).Match(_ => true, _ => false);

        new[]
            {
                (Broken: !CatalogAccepts(StatedPrerequisites.MaximumLength), Side: "less"),
                (Broken: CatalogAccepts(StatedPrerequisites.MaximumLength + 1), Side: "more")
            }
            .Where(bound => bound.Broken)
            .Select(bound =>
                $"The Catalog's {nameof(TrainingPrerequisites)} accepts {bound.Side} than the " +
                $"{StatedPrerequisites.MaximumLength} characters of Scheduling's {nameof(StatedPrerequisites)}. A text " +
                "Scheduling refuses is asked of nobody, and no one would notice (ADR 0203)")
            .ShouldHold();
    }

    // Who calls the named member, as "Owner.Method", read off the compiled bodies of the backend.
    private static IEnumerable<string> CallersOf(string type, string member)
        => CompiledCalls.To(Solution.Backend, type, member).Select(caller => $"{caller.Owner}.{caller.Name}").Distinct();
}
