using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.PersonalCalendars.GetExportByCurrentMember;
using TrainingHub.Shared;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>Exercise the calendar export through the query handler.</summary>
public sealed class GetPersonalCalendarExportByCurrentMemberQueryHandlerTests : PersonalCalendarExportTests
{
    /// <inheritdoc />
    protected override Task<PersonalCalendarExportDto> ExportAsync(PersonalCalendarQuery query, ICurrentUserService caller)
        => new GetPersonalCalendarExportByCurrentMemberQueryHandler(query, caller).Handle(new(), CancellationToken.None).AsTask();
}
