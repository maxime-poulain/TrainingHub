using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.PersonalCalendars.GetExportByCurrentMember;

/// <summary>Every commitment of the caller, to be written to a calendar file (CAL-13).</summary>
public sealed record GetPersonalCalendarExportByCurrentMemberQuery : IQuery<PersonalCalendarExportDto>;
