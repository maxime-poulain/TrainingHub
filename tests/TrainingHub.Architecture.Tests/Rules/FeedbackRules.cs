using System.Reflection;
using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.Reviews;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Who may learn who wrote an answer to a feedback survey (ADR 0220, ADR 0222), what anybody reads of it (ADR 0223), and
/// who may learn what counts against a member (ADR 0225).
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

    private const string CommentDecision = "Each public comment comes with an identifier of its own, which names that comment alone "
        + "and says nothing of the answer it belongs to.";

    // What a visitor is told. The page of comments is the envelope of every list, and is not walked into.
    private static readonly string[] ToldToAnybody = ["Rating", "Comments", "Average", "Range", "Text", "CommentId"];

    private const string Removal = "Whoever wrote a removed answer is read for that member alone and for a search an "
        + "administrator records first, and for nothing else.";

    private const string Right = "What counts against a member is kept on one feedback right, whose version settles two "
        + "removals at once and which is read for that member alone.";

    // The aggregate, the port's adapter that finds an account's own answers, the mapping of the column, and the removal,
    // which keeps the author of the answer it replaces.
    private static readonly string[] MayReadTheAuthor =
    [
        typeof(FeedbackAnswer).FullName!, typeof(FeedbackAnswerRepository).FullName!, typeof(FeedbackAnswerConfiguration).FullName!,
        typeof(RemovedAnswer).FullName!
    ];

    // The mapping and the adapter that finds an account's own removed answers. The search, which only asks whether there is
    // still somebody to find, and the query that answers it. The email to that member, the page they answer from, and the
    // warning that counts against them.
    private static readonly string[] MayReadTheAuthorOfARemoval =
    [
        typeof(RemovedAnswer).FullName!, typeof(RemovedAnswerRepository).FullName!, typeof(RemovedAnswerConfiguration).FullName!,
        typeof(AuthorSearch).FullName!, typeof(FoundAuthorQuery).FullName!,
        typeof(ParticipantAccountQuery).FullName!, typeof(FeedbackInvitationQuery).FullName!,
        typeof(FeedbackRight).FullName!, typeof(FeedbackRightRepository).FullName!
    ];

    // The aggregate itself and the answer it refuses. What the member reads and is written to, the reminder and the survey
    // they are not offered in vain, and the cleanup of what has ended.
    private static readonly string[] MayReadWhatCounts =
    [
        typeof(FeedbackRight).FullName!, typeof(FeedbackAnswer).FullName!, typeof(FeedbackProjections).FullName!,
        typeof(FeedbackInvitationQuery).FullName!, typeof(ParticipantRetentionBatch).FullName!
    ];

    private static readonly string[] WordsForAParticipant = ["Author", "Participant", "Enrollment", "Member", "User", "Account", "Email"];

    /// <summary>
    /// Only the answer, its repository and its removal read who gave it.
    /// </summary>
    /// <remarks>
    /// A use case asks the repository for the caller's own answer and never needs the name itself. The search of the
    /// administration reads the removed answer, never this one (ADR 0222).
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
    /// Only the warning and the recorded search read who wrote a removed answer.
    /// </summary>
    /// <remarks>
    /// The page of the reports is the tempting place to show them, beside the comment and without a trace of who looked.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0222", Removal)]
    public void OnlyTheWarningAndTheRecordedSearch_ReadWhoWroteARemovedAnswer() =>
        CompiledCalls.To(Solution.Backend, nameof(RemovedAnswer), $"get_{nameof(RemovedAnswer.Author)}", inQueries: true)
            .Selected("reader of the author of a removed answer")
            .Where(reader => !MayReadTheAuthorOfARemoval.Contains(reader.Owner, StringComparer.Ordinal))
            .Select(reader => $"{reader.Owner}.{reader.Name} reads RemovedAnswer.Author. An administrator learns who wrote a " +
                "comment through IFoundAuthorQuery alone, once their search and its reason are recorded")
            .ShouldHold();

    /// <summary>
    /// The search answers its author to whoever recorded it.
    /// </summary>
    /// <remarks>
    /// The identifiers the query asks for are the guard: without a search and the administrator who made it, there is no
    /// way to put the question.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0222", Removal)]
    public void TheAuthorOfARemovedAnswer_IsAskedForThroughASearchAndWhoeverMadeIt() =>
        typeof(IFoundAuthorQuery).GetMethods()
            .Selected("question about the author of a removed answer")
            .Where(question => !new[] { "authorSearchId", "requestedBy" }
                .All(name => question.GetParameters().Any(parameter => parameter.Name == name)))
            .Select(question => $"{nameof(IFoundAuthorQuery)}.{question.Name} names an author without a recorded search or " +
                "without the administrator who made it")
            .ShouldHold();

    /// <summary>
    /// No read of a survey or of a report names a participant.
    /// </summary>
    /// <remarks>
    /// The invitation alone names one, to its own holder: it says whom to thank and which enrollment may answer,
    /// and nothing of what was answered. What a recorded search answers names one, which is all it is for.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0220", Decision)]
    [ArchitectureRule("0222", Removal)]
    public void NoReadOfASurvey_NamesAParticipant() =>
        Solution.Backend
            .DeclaredTypes()
            .Where(type => type.Namespace == typeof(SessionFeedbackDto).Namespace
                           || type.Namespace == typeof(SessionFeedbackHttpResponse).Namespace
                           || type.Namespace == typeof(CommentReportDto).Namespace
                           || type.Namespace == typeof(CommentReportHttpResponse).Namespace)
            .Where(type => type != typeof(FeedbackInvitationDto)
                           && type != typeof(FoundAuthorDto)
                           && type != typeof(FoundAuthorHttpResponse))
            .Selected("read model or contract of feedback")
            .SelectMany(type => type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.PropertyType == typeof(UserId)
                                   || WordsForAParticipant.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .Select(property => $"{type.Name}.{property.Name} names a participant beside what was answered. Whoever reads a " +
                    "survey learns the averages, whoever reads a report learns the comment, and its author alone reads an answer, " +
                    "which need not say it is theirs"))
            .ShouldHold();

    /// <summary>
    /// No event tells that somebody answered.
    /// </summary>
    /// <remarks>
    /// An outbox row carries an instant and leaves in order. One per answer would say who answered and when. The
    /// reminder of a survey is the one fact allowed here: it is staged for whoever has not answered (ADR 0221). The removal
    /// of an answer is announced too, by the identifier of what the administration keeps and nothing else (ADR 0222).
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
    /// The public reviews tell the average, its range, and each comment with its own identifier, and nothing more.
    /// </summary>
    /// <remarks>
    /// The members are listed rather than some words refused. A date, a session, the stars or the identifier of the
    /// answer each look harmless beside a comment, and each helps tell who wrote it. The identifier of the comment is what a
    /// report names.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0223", PublicDecision)]
    [ArchitectureRule("0224", CommentDecision)]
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

    /// <summary>
    /// The removal of an answer is announced without its author.
    /// </summary>
    /// <remarks>
    /// The outbox keeps a delivered message for days, and its operator reads what stopped. The consumer that writes to the
    /// author asks who they are when it writes.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0222", Removal)]
    public void TheRemovalOfAnAnswer_IsAnnouncedWithoutItsAuthor() =>
        Solution.Backend
            .DeclaredTypes()
            .Where(type => type.Name.EndsWith("Event", StringComparison.Ordinal)
                           && type.Name.StartsWith("AnswerRemoved", StringComparison.Ordinal))
            .Selected("event of a removed answer")
            .SelectMany(type => type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(property => property.Name != nameof(AnswerRemovedIntegrationEvent.RemovedAnswerId))
                .Select(property => $"{type.Name}.{property.Name} leaves with the removal of an answer. Name the removed answer " +
                    "alone, and let the notice ask who wrote it"))
            .ShouldHold();

    /// <summary>
    /// What counts against a member is read for that member, and for nobody else.
    /// </summary>
    /// <remarks>
    /// The page of the reports is the tempting place again: beside a comment, the number of its author's warnings would help an
    /// administrator decide, and would tell them that two comments have one author. The words alone are judged.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0225", Right)]
    public void WhatCountsAgainstAMember_IsReadForThemAlone() =>
        new[]
            {
                nameof(FeedbackRight.ActiveWarnings), nameof(FeedbackRight.SuspendedUntil),
                nameof(FeedbackRight.HoldsWhatEnded), nameof(FeedbackRight.IsClear)
            }
            .SelectMany(question => CompiledCalls.To(Solution.Backend, nameof(FeedbackRight), question, inQueries: true)
                .Select(reader => (reader.Owner, reader.Name, Question: question)))
            .Selected("reader of what counts against a member")
            .Where(reader => !MayReadWhatCounts.Contains(reader.Owner, StringComparer.Ordinal))
            .Select(reader => $"{reader.Owner}.{reader.Name} reads FeedbackRight.{reader.Question}. A member alone reads their " +
                "warnings and their suspension. Project them for their own account, or decide the new reader in a record")
            .ShouldHold();
}
