using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes training sessions through EF Core.
/// </summary>
public sealed class TrainingSessionRepository(SchedulingDbContext schedulingDbContext) : ITrainingSessionRepository
{
    /// <summary>
    /// Finds a session by identifier, or <see langword="null"/> when there is none.
    /// </summary>
    /// <remarks>
    /// The occurrences come with it without being asked for: the model includes them in every read
    /// of a session, so no caller can hold an aggregate that is missing the part its rules need.
    /// </remarks>
    public async Task<TrainingSession?> GetByIdAsync(
        TrainingSessionId id,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .FirstOrDefaultAsync(session => session.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Finds every session of a training, whoever its trainer.
    /// </summary>
    public async Task<IReadOnlyList<TrainingSession>> GetByTrainingIdAsync(
        TrainingId trainingId,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .Where(session => session.TrainingId == trainingId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Finds every session of a trainer, whatever its training.
    /// </summary>
    public async Task<IReadOnlyList<TrainingSession>> GetByTrainerIdAsync(
        TrainerId trainerId,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .Where(session => session.TrainerId == trainerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Registers a new session to be written when the unit of work commits.
    /// </summary>
    public void Add(TrainingSession trainingSession)
    {
        schedulingDbContext.TrainingSessions.Add(trainingSession);
    }

    /// <summary>
    /// Marks a session as changed.
    /// </summary>
    public void Update(TrainingSession trainingSession)
    {
        schedulingDbContext.MarkRootAsChanged(trainingSession);
    }

    /// <summary>
    /// Registers a session for removal, its occurrences with it.
    /// </summary>
    public void Delete(TrainingSession trainingSession)
    {
        schedulingDbContext.TrainingSessions.Remove(trainingSession);
    }
}
