using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// The session is read whole and nothing is tracked. Which classes a colleague was still to teach is the session's to
/// say, so that it silences a request to give a class back for exactly the colleagues told here.
/// </remarks>
public sealed class FreedColleagueQuery(SchedulingDbContext schedulingDbContext) : IFreedColleagueQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<FreedColleagueDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var id = TrainingSessionId.Create(trainingSessionId);
        var session = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return session is null
            ? []
            : [.. FreedColleagues.ClassesTheyWereToTeach(session)
                .GroupBy(item => item.ReplacementTrainerId!)
                .Select(held => new FreedColleagueDto(
                    held.Key.Value,
                    [.. held.Select(item => item.Schedule.StartsAt)],
                    held.Any(item => FreedColleagues.WereAskedBack(session, item.Id))))];
    }
}
