using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;

/// <summary>Reject empty identifiers before loading the declaration.</summary>
public sealed class GetAbsenceReportsByOccurrenceQueryValidator : AbstractValidator<GetAbsenceReportsByOccurrenceQuery>
{
    /// <summary>Validate the route identifiers.</summary>
    public GetAbsenceReportsByOccurrenceQueryValidator()
    {
        RuleFor(item => item.TrainingSessionId).NotEmpty();
        RuleFor(item => item.TrainingOccurrenceId).NotEmpty();
    }
}
