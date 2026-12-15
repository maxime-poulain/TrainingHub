using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// Builds the <see cref="SessionCancellation"/> a trainer asks for, from the cause and the note
/// they sent, once for both stacks.
/// </summary>
/// <remarks>
/// The cause and the note are each asked of their own value object, and both refusals are
/// gathered, so a trainer who got both wrong hears about the two at once. No note sent is no note.
/// </remarks>
public static class SessionCancellationFactory
{
    /// <summary>
    /// Builds the cancellation the trainer asked for.
    /// </summary>
    /// <param name="cause">The name of the cause the trainer chose.</param>
    /// <param name="note">What the trainer wrote, or <see langword="null"/> when nothing was.</param>
    /// <param name="canceledBy">The account canceling the session.</param>
    /// <param name="now">The present instant, which the cancellation records.</param>
    /// <returns>The cancellation, or every refusal of its parts.</returns>
    public static Result<SessionCancellation> ByTheTrainer(string cause, string? note, UserId canceledBy, DateTimeOffset now)
    {
        var errors = new ErrorCollection();
        CancellationNote? written = null;

        if (note is not null)
        {
            CancellationNote.Create(note).Switch(value => written = value, errors.AddErrors);
        }

        SessionCancellation? cancellation = null;
        SessionCancellation.Create(cause, canceledBy, now, written)
            .Switch(value => cancellation = value, errors.AddErrors);

        return errors.ToResult(cancellation!);
    }
}
