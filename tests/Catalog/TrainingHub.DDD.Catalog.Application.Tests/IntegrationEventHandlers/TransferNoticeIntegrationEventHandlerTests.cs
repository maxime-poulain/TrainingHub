using TrainingHub.Shared.Catalog.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace TrainingHub.DDD.Catalog.Application.Tests.IntegrationEventHandlers;

/// <summary>
/// Behavior covered for <see cref="SendTransferNoticesWhenTrainingTransferredIntegrationEventHandler"/>:
/// both trainers are told a training changed hands, each in their own language, and an absence on
/// one side neither silences the other nor throws (ADR 0155).
/// </summary>
public sealed class TransferNoticeIntegrationEventHandlerTests
{
    private const string Title = "Advanced domain modeling";

    private readonly Guid _trainingId = Guid.NewGuid();
    private readonly Guid _giverId = Guid.NewGuid();
    private readonly Guid _recipientId = Guid.NewGuid();
    private readonly Mock<ITrainingTitleQuery> _titleQuery = new();
    private readonly Mock<ITrainerAccountQuery> _accountQuery = new();
    private readonly Mock<INotificationComposer> _composer = new();
    private readonly Mock<IEmailSender> _emailSender = new();

    /// <summary>
    /// Handle, a transfer, tells the giver whom it went to and the recipient whom it came from, each
    /// at their own address and in their own language.
    /// </summary>
    [Fact]
    public async Task Handle_ATransfer_TellsBothTrainers_EachInTheirLanguage()
    {
        TitleIsKnown();
        Account(_giverId, "ada@example.com", "Ada", "Lovelace", "fr");
        Account(_recipientId, "grace@example.com", "Grace", "Hopper", "ru");
        _composer.Setup(composer => composer.TrainingHandedOver("fr", "Ada Lovelace", Title, "Grace Hopper"))
            .Returns(new Notification("handed over", "the giver's body"));
        _composer.Setup(composer => composer.TrainingReceived("ru", "Grace Hopper", Title, "Ada Lovelace"))
            .Returns(new Notification("received", "the recipient's body"));

        await Sut().HandleAsync(Transfer(), CancellationToken.None);

        _emailSender.Verify(sender => sender.SendAsync(
                It.Is<EmailMessage>(message => message.Recipient == "ada@example.com" && message.Body == "the giver's body"),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _emailSender.Verify(sender => sender.SendAsync(
                It.Is<EmailMessage>(message => message.Recipient == "grace@example.com" && message.Body == "the recipient's body"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Handle, a giver with no account left, still tells the recipient, without naming the giver.
    /// </summary>
    [Fact]
    public async Task Handle_AGiverWithNoAccount_StillTellsTheRecipient_WithoutAName()
    {
        TitleIsKnown();
        Account(_recipientId, "grace@example.com", "Grace", "Hopper", null);
        _composer.Setup(composer => composer.TrainingReceived(null, "Grace Hopper", Title, null))
            .Returns(new Notification("received", "the recipient's body"));

        await Sut().HandleAsync(Transfer(), CancellationToken.None);

        _emailSender.Verify(sender => sender.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Once);
        _emailSender.Verify(sender => sender.SendAsync(
                It.Is<EmailMessage>(message => message.Recipient == "grace@example.com"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Handle, a training gone since, tells nobody and does not throw: a retry would read the same
    /// absence (ADR 0033).
    /// </summary>
    [Fact]
    public async Task Handle_ATrainingGoneSince_TellsNobody()
    {
        _titleQuery
            .Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());

        await Sut().HandleAsync(Transfer(), CancellationToken.None);

        _emailSender.Verify(sender => sender.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private SendTransferNoticesWhenTrainingTransferredIntegrationEventHandler Sut() => new(
        _titleQuery.Object,
        _accountQuery.Object,
        _composer.Object,
        _emailSender.Object,
        NullLogger<SendTransferNoticesWhenTrainingTransferredIntegrationEventHandler>.Instance);

    private TrainingTransferredIntegrationEvent Transfer() => new(_trainingId, _giverId, _recipientId);

    private void TitleIsKnown() =>
        _titleQuery
            .Setup(query => query.FindTitlesAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(_trainingId)), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [_trainingId] = Title });

    private void Account(Guid trainerId, string address, string firstname, string lastname, string? language) =>
        _accountQuery
            .Setup(query => query.GetByTrainerIdAsync(trainerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrainerAccountDto(address, firstname, lastname, language));
}
