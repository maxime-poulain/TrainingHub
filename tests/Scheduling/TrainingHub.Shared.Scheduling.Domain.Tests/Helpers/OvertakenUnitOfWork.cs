namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// A unit of work somebody else commits ahead of: the first rival runs just before the first save, the
/// second before the second one, so a race is forced instead of waited for.
/// </summary>
/// <remarks>
/// On SQL Server the row versions then settle the race. SQLite has none, so there a rival ends by throwing
/// the conflict the server would have answered.
/// </remarks>
/// <param name="inner">The unit of work that saves.</param>
/// <param name="rivals">What commits before each save, in order.</param>
public sealed class OvertakenUnitOfWork(ISchedulingUnitOfWork inner, params Func<Task>[] rivals) : ISchedulingUnitOfWork
{
    /// <summary>How many times the use case tried to save.</summary>
    public int Saves { get; private set; }

    /// <inheritdoc />
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var turn = Saves++;
        if (turn < rivals.Length)
        {
            await rivals[turn]();
        }

        return await inner.SaveChangesAsync(cancellationToken);
    }
}
