namespace TrainingHub.Shared.Application.Notifications;

/// <summary>Simulates a logistics text for a member without collecting a phone number.</summary>
public interface ISmsSender
{
    /// <summary>Addresses a localized alert to the account in this delivery scope.</summary>
    Task SendAsync(Guid accountId, string text, CancellationToken cancellationToken);
}
