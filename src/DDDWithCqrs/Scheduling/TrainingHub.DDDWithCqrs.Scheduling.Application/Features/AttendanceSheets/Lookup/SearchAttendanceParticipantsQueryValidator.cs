using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;

/// <summary>Requires both names within the account holder's name limits.</summary>
public sealed class SearchAttendanceParticipantsQueryValidator : AbstractValidator<SearchAttendanceParticipantsQuery>
{
    /// <summary>Defines the name constraints.</summary>
    public SearchAttendanceParticipantsQueryValidator()
    {
        RuleFor(query => query.Firstname).NotEmpty().MaximumLength(50);
        RuleFor(query => query.Lastname).NotEmpty().MaximumLength(50);
    }
}
