using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.CQS;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.PersonalCalendars.GetByCurrentMember;

/// <summary>One page of the caller’s commitments.</summary>
public sealed record GetPersonalCalendarByCurrentMemberQuery(PageRequest Paging) : IQuery<PagedResult<PersonalCalendarEntryDto>>;
