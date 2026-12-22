using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What may be kept of an anonymous answer (ADR 0204).
/// </summary>
/// <remarks>
/// Every functional test would stay green if a survey also kept the answers it adds up, the instant of each
/// receipt or an event per answer. Each of these would let somebody match an answer to its author, so the stored
/// members are listed here by name and an answer may be held by nothing.
/// </remarks>
public sealed class FeedbackRules
{
    private const string Decision = "The survey stores a receipt per enrollment and one tally, and never an answer.";

    // Whom it is about, until when, who has answered, the totals, and what every aggregate root carries.
    private static readonly string[] KnownColumns =
    [
        "Id", "TrainingSessionId", "ClosesAt", "Receipts", "CreatedOn", "ModifiedOn", "RowVersion",
        "Tally.AnswerCount", "Tally.ContentPoints", "Tally.TrainerPoints", "Tally.OrganizationPoints", "Tally.RecommendationPoints"
    ];

    /// <summary>
    /// The survey's table, keeps totals and receipts alone.
    /// </summary>
    /// <remarks>
    /// Read from the EF Core model, so a shadow property, a navigation to a table of answers and a new column all
    /// count. A new column is not forbidden: it is added here once somebody has asked what it reveals.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0204", Decision)]
    public void TheSurveysTable_KeepsTotalsAndReceiptsAlone()
    {
        using var context = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>().UseSqlServer("Server=unused").Options);
        var survey = context.Model.FindEntityType(typeof(FeedbackSurvey))!;

        survey.GetProperties().Select(property => property.Name)
            .Concat(survey.GetComplexProperties().SelectMany(PartsOf))
            .Concat(survey.GetNavigations().Select(navigation => navigation.Name))
            .Selected("stored member of a feedback survey")
            .Except(KnownColumns, StringComparer.Ordinal)
            .Select(member => $"FeedbackSurvey stores '{member}', which is neither a total nor a receipt. Say in ADR 0204 what it " +
                "lets a reader of the database learn about one answer, or do not store it")
            .ShouldHold();
    }

    /// <summary>
    /// No type, holds an answer or one of its ratings.
    /// </summary>
    /// <remarks>
    /// An answer is a parameter that ends in the tally. A field of that type, in an entity, an event, a message or a
    /// read model, would let it outlive the call. Fields are read, so a private one counts too.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0204", Decision)]
    public void NoType_HoldsAnAnswer() =>
        Solution.Backend
            .DeclaredTypes()
            .Where(type => type != typeof(FeedbackAnswer) && type != typeof(FeedbackRating) && !IsGenerated(type))
            .Selected("type of the backend")
            .SelectMany(type => type
                .GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(field => Mentions(field.FieldType))
                .Select(field => $"{type.Name} holds an answer in '{field.Name}'. An answer lives only while it is added to the tally, " +
                    "so nothing can tie it to its author"))
            .ShouldHold();

    /// <summary>
    /// No event, tells that somebody answered.
    /// </summary>
    /// <remarks>
    /// An outbox row carries an instant and leaves in order. One per answer would date each of them.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0204", Decision)]
    public void NoEvent_TellsThatSomebodyAnswered() =>
        Solution.Backend
            .DeclaredTypes()
            .Where(type => type.Name.EndsWith("Event", StringComparison.Ordinal))
            .Selected("event")
            .Where(type => type.Namespace!.Contains(nameof(FeedbackSurvey), StringComparison.Ordinal)
                           || type.Name.Contains("Feedback", StringComparison.Ordinal)
                           || type.Name.Contains("Survey", StringComparison.Ordinal))
            .Select(type => $"{type.FullName} announces something about a survey. Who answered and when would leave with it")
            .ShouldHold();

    private static IEnumerable<string> PartsOf(IComplexProperty complex) =>
        complex.ComplexType.GetProperties().Select(property => $"{complex.Name}.{property.Name}")
            .Concat(complex.ComplexType.GetComplexProperties().SelectMany(PartsOf));

    // A closure or an async method's state machine keeps a parameter for the duration of the call.
    private static bool IsGenerated(Type type) => type.Name.Contains('<', StringComparison.Ordinal);

    private static bool Mentions(Type type) =>
        type == typeof(FeedbackAnswer) || type == typeof(FeedbackRating)
        || (type.IsGenericType && type.GetGenericArguments().Any(Mentions))
        || (type.IsArray && Mentions(type.GetElementType()!));
}
