using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using NetArchTest.Rules;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What ADR 0031 claims about how email leaves the system, held to.
/// </summary>
/// <remarks>
/// One claim, because it is the one the record actually rests on: that changing mail provider is
/// configuration rather than code. The behavioral half — that a committed fact really leaves the
/// host as an SMTP message — is proven where behavior is proven, by <c>EmailTest</c> in the
/// shared kit, against a real server.
/// </remarks>
public sealed class EmailDeliveryRules
{
    // The namespaces, not the package name. NetArchTest matches what types are declared in, and
    // MailKit declares MailKit.* and MimeKit.* — so a rule written against the package id alone
    // would miss the MIME half, and every message is composed in that half before it is sent.
    private static readonly string[] MailProtocolNamespaces = ["MailKit", "MimeKit"];

    /// <summary>
    /// Only the infrastructure, speaks SMTP.
    /// </summary>
    [Fact]
    [ArchitectureRule("0031",
        "one project speaks the mail protocol, so changing provider is a configuration value and not a rewrite")]
    public void OnlyTheInfrastructure_SpeaksSmtp()
    {
        // Every backend assembly but the one adapter's, the same line the object store holds for
        // "Amazon": the claim is not that some layer is insulated — it is that exactly one place
        // in the product has ever heard of the mail client, which is what makes the provider
        // swappable at all. The application layer owns the port; the moment it also named the
        // client, the port would be decoration around a dependency it exists to prevent.
        var everywhereElse = Solution.Backend
            .Where(assembly => assembly != Solution.SharedInfrastructure)
            .ToArray();

        foreach (var assembly in everywhereElse)
        {
            Types.InAssembly(assembly)
                .Should()
                .NotHaveDependencyOnAny(MailProtocolNamespaces)
                .GetResult()
                .ShouldHold();
        }
    }

    /// <summary>
    /// A transfer, is told to both trainers by a consumer that writes to each.
    /// </summary>
    /// <remarks>
    /// A transfer asks nothing of its recipient, so the notice is the only way either trainer learns
    /// that a training changed hands (ADR 0155). The rule finds the Catalog's consumers of the fact
    /// and fails when none of them sends email; which of the two trainers each notice reaches is
    /// proven by <c>TransferNoticeIntegrationEventHandlerTests</c> and, through real SMTP, by the
    /// TestKit's <c>TrainingTransferTest.ATransfer_IsToldToBothTrainers_ThroughRealSmtp</c>.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0155",
        "both trainers are told when a training changes hands, each at their account's address and in their own language")]
    public void ATransfer_IsToldToTheTrainersByAConsumerThatWritesToThem()
    {
        var consumers = Solution.CatalogApplication.DeclaredTypes()
            .Where(type => type.GetInterfaces().Contains(
                typeof(IIntegrationEventHandler<TrainingTransferredIntegrationEvent>)))
            .Selected("consumer of a transfer")
            .ToList();

        consumers
            .Where(consumer => consumer.GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => parameter.ParameterType == typeof(IEmailSender)))
            .Should().NotBeEmpty(
                "a transfer asks nothing of its recipient, and a consumer that writes to both trainers " +
                "is the only way either learns the training changed hands (ADR 0155)");
    }
}
