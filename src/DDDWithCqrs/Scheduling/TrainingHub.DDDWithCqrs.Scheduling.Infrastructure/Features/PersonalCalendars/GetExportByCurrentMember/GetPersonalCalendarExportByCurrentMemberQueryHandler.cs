using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.PersonalCalendars.GetExportByCurrentMember;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.PersonalCalendars.GetExportByCurrentMember;

/// <summary>Reads the caller's commitments through the definition "My commitments" uses.</summary>
public sealed class GetPersonalCalendarExportByCurrentMemberQueryHandler(IPersonalCalendarQuery calendar, ICurrentUserService caller)
    : IQueryHandler<GetPersonalCalendarExportByCurrentMemberQuery, PersonalCalendarExportDto>
{
    /// <inheritdoc />
    public async ValueTask<PersonalCalendarExportDto> Handle(
        GetPersonalCalendarExportByCurrentMemberQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await calendar.GetExportAsync(caller, cancellationToken);
    }
}
