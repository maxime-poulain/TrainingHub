using System.Text.RegularExpressions;
using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Infrastructure.Email;
using NetArchTest.Rules;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What ADR 0031 claims about how email leaves the system, held to.
/// </summary>
/// <remarks>
/// The record rests on one claim: that changing mail provider is configuration rather than code.
/// The behavioral half — that a committed fact really leaves the host as an SMTP message — is
/// proven where behavior is proven, by <c>EmailTest</c> in the shared kit, over a real connection.
/// ADR 0217 adds the other side of the same claim: the provider is somebody's relay, and this
/// repository ships none.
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

    // Development mail servers by the names their images and their documentation carry.
    private static readonly string[] MailServers =
        ["mailpit", "mailhog", "maildev", "mailcatcher", "smtp4dev", "papercut", "greenmail", "inbucket"];

    /// <summary>
    /// No living file, names a mail server.
    /// </summary>
    /// <remarks>
    /// The records keep the name of the server the suites and the compose file once started, because
    /// they are history (ADR 0039). Everywhere else a name would send a developer to an inbox that is
    /// not there, or start one. This file is left out for the list above, and another checkout under
    /// <c>.claude/worktrees</c> because it answers for its own branch.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0217",
        "the hosts deliver through a relay somebody names, and this repository ships no mail server, not " +
        "even for a developer or a test")]
    public void NoLivingFile_NamesAMailServer() =>
        SourceTree.AllFiles
            .Select(file => (Path: file, Name: SourceTree.Relative(file)))
            .Where(file => !file.Name.StartsWith("docs/adr/", StringComparison.Ordinal)
                           && !file.Name.StartsWith(".claude/worktrees/", StringComparison.Ordinal)
                           && !file.Name.EndsWith($"/{nameof(EmailDeliveryRules)}.cs", StringComparison.Ordinal))
            .Selected("file of this repository outside its records")
            .SelectMany(file => SourceTree.ReadLines(file.Path)
                .Select((line, index) => (file.Name, Number: index + 1, Line: line)))
            .SelectMany(line => MailServers
                .Where(server => line.Line.Contains(server, StringComparison.OrdinalIgnoreCase))
                .Select(server =>
                    $"{line.Name}:{line.Number} names '{server}'. A developer names a relay in " +
                    "appsettings.Local.json and the suites receive with SmtpReceiver, so nothing here " +
                    "starts a mail server or tells a reader to look into one"))
            .ShouldHold();

    /// <summary>
    /// The compose file, passes the relay by name alone, to every service that sends.
    /// </summary>
    /// <remarks>
    /// A value written here is either somebody's relay, credentials included, in a public repository,
    /// or a server the compose file would have to start. The names come from the options, so a key
    /// added there is asked for here.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0217",
        "both API services list every Smtp variable without a value, and docker compose fills them from the " +
        "shell or from a .env file")]
    public void TheComposeFile_PassesTheRelayByNameAlone()
    {
        var expected = typeof(SmtpOptions).GetProperties()
            .Select(property => $"- {SmtpOptions.SectionName}__{property.Name}")
            .Selected("option of the relay")
            .ToList();

        ComposeServices()
            .Where(service => service.Lines.Any(line =>
                line.StartsWith("- ConnectionStrings__", StringComparison.Ordinal)))
            .Selected("service of docker-compose.yaml that runs an API host")
            .SelectMany(service =>
            {
                var actual = service.Lines
                    .Where(line => line.StartsWith($"- {SmtpOptions.SectionName}__", StringComparison.Ordinal))
                    .ToList();

                return actual.Except(expected, StringComparer.Ordinal)
                    .Select(line =>
                        $"docker-compose.yaml gives '{service.Name}' the line '{line.Split('=')[0]}' with a value, " +
                        "or for an option that does not exist. The relay and its credentials belong to the " +
                        "developer's shell or .env file")
                    .Concat(expected.Except(actual, StringComparer.Ordinal)
                        .Select(line =>
                            $"docker-compose.yaml does not pass '{line}' to '{service.Name}', so a relay that " +
                            "needs it cannot be named for that container"));
            })
            .ShouldHold();
    }

    /// <summary>
    /// The relay's variables, never leave the machine.
    /// </summary>
    [Fact]
    [ArchitectureRule("0217",
        "git ignores the .env file that holds the relay's credentials, and the Docker build context excludes it")]
    public void TheRelaysVariables_NeverLeaveTheMachine() =>
        new[] { (File: ".gitignore", Entry: ".env"), (File: ".dockerignore", Entry: "**/.env") }
            .Selected("ignore file")
            .Where(pair => !SourceTree.ReadLines(Path.Combine(SourceTree.RepositoryRoot, pair.File))
                .Select(line => line.Trim())
                .Contains(pair.Entry, StringComparer.Ordinal))
            .Select(pair =>
                $"{pair.File} does not list {pair.Entry}. Without that entry the credentials of a developer's " +
                "relay are one git add or docker build away from leaving the machine")
            .ShouldHold();

    /// <summary>Each service of the compose file, with its lines trimmed.</summary>
    private static IEnumerable<(string Name, IReadOnlyList<string> Lines)> ComposeServices()
    {
        var name = "";
        var lines = new List<string>();

        foreach (var line in SourceTree.ReadLines(Path.Combine(SourceTree.RepositoryRoot, "docker-compose.yaml")))
        {
            if (Regex.IsMatch(line, @"^  [\w-]+:$", RegexOptions.None, TimeSpan.FromSeconds(1)))
            {
                yield return (name, lines);
                (name, lines) = (line.Trim().TrimEnd(':'), []);
            }
            else
            {
                lines.Add(line.Trim());
            }
        }

        yield return (name, lines);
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
