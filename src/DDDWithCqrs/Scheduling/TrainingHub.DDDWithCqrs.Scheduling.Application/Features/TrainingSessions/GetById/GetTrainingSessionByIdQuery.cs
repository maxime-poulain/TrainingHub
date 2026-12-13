using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;

/// <summary>
/// Reads one training session, and only if the caller is its trainer.
/// </summary>
/// <param name="id">The identifier of the session.</param>
public sealed class GetTrainingSessionByIdQuery(Guid id) : IQuery<TrainingSessionDto?>
{
    /// <summary>
    /// The identifier of the session.
    /// </summary>
    public Guid Id { get; } = id;
}
