using TrainingHub.DDD.Scheduling.Application.Services.PersonalCalendarServices;
using TrainingHub.Shared;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.PersonalCalendarServices;

/// <summary>Exercise the calendar export through the Application Service.</summary>
public sealed class PersonalCalendarExportApplicationServiceTests : PersonalCalendarExportTests
{
    /// <inheritdoc />
    protected override Task<PersonalCalendarExportDto> ExportAsync(PersonalCalendarQuery query, ICurrentUserService caller)
        => new PersonalCalendarApplicationService(query, caller).GetExportAsync(CancellationToken.None);
}
