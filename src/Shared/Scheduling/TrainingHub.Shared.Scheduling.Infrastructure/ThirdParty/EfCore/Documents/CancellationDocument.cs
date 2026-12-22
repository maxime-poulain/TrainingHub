using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Cancellation</c> column: why, when and by whom a session was canceled, written as one
/// JSON document and rebuilt through the domain's factories.
/// </summary>
/// <remarks>
/// A value object made of value objects — a cause, an instant, an optional account, an optional
/// note — so the document holds plain parts and the cancellation comes back through the factory
/// that matches who decided it (ADR 0115).
/// </remarks>
internal static class CancellationDocument
{
    private const string Column = "Cancellation";

    /// <summary>
    /// Writes a cancellation as the document its column holds.
    /// </summary>
    /// <param name="cancellation">The cancellation.</param>
    /// <returns>The JSON document.</returns>
    public static string Write(SessionCancellation cancellation)
        => StoredDocument.Write(new StoredCancellation(
            cancellation.Cause.Name,
            cancellation.CanceledAt,
            cancellation.CanceledBy?.Value,
            cancellation.Note?.Value));

    /// <summary>
    /// Rebuilds a cancellation from the document its column holds.
    /// </summary>
    /// <param name="json">The JSON document.</param>
    /// <returns>The cancellation.</returns>
    public static SessionCancellation Read(string json)
    {
        var stored = StoredDocument.Read<StoredCancellation>(json, Column);

        return stored.CanceledBy is null
            ? SessionCancellation.ByTheSystem(CancellationCause.FromName(stored.Cause), stored.CanceledAt)
            : StoredValue.Read(
                SessionCancellation.Create(
                    StoredValue.Read(CancellationCause.ChosenByTheTrainer(stored.Cause), Column),
                    UserId.Create(stored.CanceledBy.Value),
                    stored.CanceledAt,
                    stored.Note is null ? null : StoredValue.Read(CancellationNote.Create(stored.Note), Column)),
                Column);
    }

    private sealed record StoredCancellation(string Cause, DateTimeOffset CanceledAt, Guid? CanceledBy, string? Note);
}
