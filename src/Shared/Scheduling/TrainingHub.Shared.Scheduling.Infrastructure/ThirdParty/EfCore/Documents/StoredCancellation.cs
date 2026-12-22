using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The storage shape of a <see cref="SessionCancellation"/> inside a document, whether it ended
/// the whole session or one of its occurrences.
/// </summary>
internal sealed record StoredCancellation(string Cause, DateTimeOffset CanceledAt, Guid? CanceledBy, string? Note)
{
    /// <summary>
    /// Takes the storage shape of a cancellation.
    /// </summary>
    public static StoredCancellation From(SessionCancellation cancellation) => new(
        cancellation.Cause.Name, cancellation.CanceledAt, cancellation.CanceledBy?.Value, cancellation.Note?.Value);

    /// <summary>
    /// What the factory that matches who decided it answers for these parts.
    /// </summary>
    public Result<SessionCancellation> ToCancellation(string column) => CanceledBy is null
        ? Result<SessionCancellation>.Success(
            SessionCancellation.ByTheSystem(CancellationCause.FromName(Cause), CanceledAt))
        : SessionCancellation.Create(
            StoredValue.Read(CancellationCause.ChosenByTheTrainer(Cause), column),
            UserId.Create(CanceledBy.Value),
            CanceledAt,
            Note is null ? null : StoredValue.Read(CancellationNote.Create(Note), column));
}
