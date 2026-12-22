using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetClasses;

/// <summary>Refuses a <see cref="GetMakeUpClassesByMissedOccurrenceQuery"/> whose identifiers are empty.</summary>
public sealed class GetMakeUpClassesByMissedOccurrenceQueryValidator : AbstractValidator<GetMakeUpClassesByMissedOccurrenceQuery>
{
    /// <summary>Declares the rules.</summary>
    public GetMakeUpClassesByMissedOccurrenceQueryValidator()
    {
        RuleFor(query => query.EnrollmentId).NotEmpty();
        RuleFor(query => query.TrainingOccurrenceId).NotEmpty();
    }
}
