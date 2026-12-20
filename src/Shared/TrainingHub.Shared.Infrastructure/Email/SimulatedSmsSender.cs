using TrainingHub.Shared.Application.Notifications;

namespace TrainingHub.Shared.Infrastructure.Email;

/// <summary>
/// Holds simulated texts only for the lifetime of the delivery scope.
/// No phone numbers, logs, durable records or network connections are involved.
/// </summary>
public sealed class SimulatedSmsSender : ISmsSender
{
    private readonly List<(Guid AccountId, string Text)> _messages = [];

    /// <summary>A read-only view of this scope's simulated deliveries.</summary>
    public IReadOnlyList<(Guid AccountId, string Text)> Messages => _messages.AsReadOnly();

    /// <inheritdoc />
    public Task SendAsync(Guid accountId, string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("A simulated text must have a recipient.", nameof(accountId));
        }

        _messages.Add((accountId, text));
        return Task.CompletedTask;
    }
}
