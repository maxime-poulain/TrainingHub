using System.Reflection;
using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Reviews;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Who may learn who wrote an answer to a feedback survey (ADR 0220), and what anybody reads of it (ADR 0223).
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

    private const string PublicDecision = "Anybody reads the average of the ratings with a range, and the comments one page at a "
        + "time, on the public page of the training or of the trainer they are about. Nothing there says who wrote, when, about which "
        + "session, or with how many stars.";

    // What a visitor is told. The page of comments is the envelope of every list, and is not walked into.
    private static readonly string[] ToldToAnybody = ["Rating", "Comments", "Average", "Range", "Text"];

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

    /// <summary>
    /// The public reviews tell the average, its range and the text of the comments, and nothing more.
    /// </summary>
    /// <remarks>
    /// The members are listed rather than some words refused. A date, a session, the stars or an identifier each
    /// look harmless beside a comment, and each helps tell who wrote it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0223", PublicDecision)]
    public void ThePublicReviews_TellNothingAboutAnAnswerButItsText() =>
        Reached(typeof(PublicReviewsDto))
            .Concat(Reached(typeof(PublicReviewsHttpResponse)))
            .Selected("read model or contract of the public reviews")
            .SelectMany(type => type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => !ToldToAnybody.Contains(property.Name, StringComparer.Ordinal))
                .Select(property => $"{type.Name}.{property.Name} is told to anybody beside a rating or a comment. Whoever knows the " +
                    "participants of a session can use it to tell who wrote. Leave it out, or decide it in a new record"))
            .ShouldHold();

    /// <summary>
    /// Which answers are public, and in which order, is decided in one place for both stacks.
    /// </summary>
    /// <remarks>
    /// A second definition would agree today, and diverge the day a comment is hidden in one of them.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0223", "which ratings and comments are public, and in which order, is defined once for both stacks")]
    public void ThePublicReviews_AreDefinedOnce_ForBothStacks()
    {
        string[] readers = ["FeedbackAnswerRepository", "GetReviewsByTrainingIdQueryHandler", "GetReviewsByTrainerIdQueryHandler"];

        CallersOf(nameof(PublishedReviews.CommentsOn)).Should().BeEquivalentTo(readers,
            "each stack pages the comments through the one definition, and nothing else selects them (ADR 0223)");
        CallersOf(nameof(PublishedReviews.GetTrainingRatingAsync))
            .Union(CallersOf(nameof(PublishedReviews.GetTrainerRatingAsync)))
            .Should().BeEquivalentTo(readers,
                "each stack adds the ratings up through the one definition, and nothing else does (ADR 0223)");
    }

    private static IEnumerable<string> CallersOf(string method) =>
        CompiledCalls.To(Solution.Backend, nameof(PublishedReviews), method)
            .Select(caller => caller.Owner.Split('.')[^1])
            .Distinct();

    // The type and every read model or contract its members hold, through a page of them too.
    private static IEnumerable<Type> Reached(Type type) =>
        type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.PropertyType is { IsGenericType: true } page ? page.GenericTypeArguments[0] : property.PropertyType)
            .Where(held => held.Namespace == type.Namespace)
            .SelectMany(Reached)
            .Prepend(type);
}
