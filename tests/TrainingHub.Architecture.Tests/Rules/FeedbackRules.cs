using System.Reflection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Who may learn who wrote an answer to a feedback survey (ADR 0220).
/// </summary>
/// <remarks>
/// The answer names its author, because a published comment has to be changed, erased and answered for. Every
/// functional test would stay green if a new screen, response or event named them too, so each way out is
/// watched here.
/// </remarks>
public sealed class FeedbackRules
{
    private const string Decision = "Each answer is stored with the member ID of its author, and no response, message or event "
        + "ever names that author to the public, the trainer or another participant.";

    // The aggregate, the port's adapter that finds an account's own answers, and the mapping of the column.
    private static readonly string[] MayReadTheAuthor =
        [typeof(FeedbackAnswer).FullName!, typeof(FeedbackAnswerRepository).FullName!, typeof(FeedbackAnswerConfiguration).FullName!];

    private static readonly string[] WordsForAParticipant = ["Author", "Participant", "Enrollment", "Member", "User", "Account", "Email"];

    /// <summary>
    /// Only the answer and its repository read who gave it.
    /// </summary>
    /// <remarks>
    /// A use case asks the repository for the caller's own answer and never needs the name itself. The search
    /// the administration will have (#471) is a new reader, added here by the record that decides it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0220", Decision)]
    public void OnlyTheAnswerAndItsRepository_ReadWhoGaveIt() =>
        CompiledCalls.To(Solution.Backend, nameof(FeedbackAnswer), $"get_{nameof(FeedbackAnswer.Author)}", inQueries: true)
            .Selected("reader of the author of an answer")
            .Where(reader => !MayReadTheAuthor.Contains(reader.Owner, StringComparer.Ordinal))
            .Select(reader => $"{reader.Owner}.{reader.Name} reads FeedbackAnswer.Author. Ask IFeedbackAnswerRepository for the " +
                "caller's own answer instead: whoever holds the author can show them")
            .ShouldHold();

    /// <summary>
    /// No read of a survey names a participant.
    /// </summary>
    /// <remarks>
    /// The invitation alone names one, to its own holder: it says whom to thank and which enrollment may answer,
    /// and nothing of what was answered.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0220", Decision)]
    public void NoReadOfASurvey_NamesAParticipant() =>
        Solution.Backend
            .DeclaredTypes()
            .Where(type => type.Namespace == typeof(SessionFeedbackDto).Namespace
                           || type.Namespace == typeof(SessionFeedbackHttpResponse).Namespace)
            .Where(type => type != typeof(FeedbackInvitationDto))
            .Selected("read model or contract of feedback")
            .SelectMany(type => type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.PropertyType == typeof(UserId)
                                   || WordsForAParticipant.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .Select(property => $"{type.Name}.{property.Name} names a participant beside what was answered. Whoever reads a " +
                    "survey learns the averages, and its author alone reads an answer, which need not say it is theirs"))
            .ShouldHold();

    /// <summary>
    /// No event tells that somebody answered.
    /// </summary>
    /// <remarks>
    /// An outbox row carries an instant and leaves in order. One per answer would say who answered and when. The
    /// reminder of a survey is the one fact allowed here: it is staged for whoever has not answered (ADR 0221).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0220", Decision)]
    [ArchitectureRule("0221", "The fact names an enrollment that has not answered, and never one that has.")]
    public void NoEvent_TellsThatSomebodyAnswered() =>
        Solution.Backend
            .DeclaredTypes()
            .Where(type => type.Name.EndsWith("Event", StringComparison.Ordinal))
            .Selected("event")
            .Where(type => type.Namespace!.Contains("Feedback", StringComparison.Ordinal)
                           || type.Name.Contains("Feedback", StringComparison.Ordinal)
                           || type.Name.Contains("Survey", StringComparison.Ordinal))
            .Where(type => type != typeof(FeedbackReminderDueIntegrationEvent))
            .Select(type => $"{type.FullName} announces something about a survey. Who answered and when would leave with it")
            .ShouldHold();
}
