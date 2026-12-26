using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// The valid training request every suite starts from.
/// </summary>
/// <remarks>
/// It existed five times, under five names — <c>CreateValidTrainingRequest</c>, <c>ValidCreation</c>
/// and three separate <c>Creation</c> methods — with the same five field values in each. That is
/// the shape of duplication that survives review: each copy is small, obviously correct, and only
/// wrong once the contract gains a required field and four of the five are found by the compiler
/// while the fifth is found by a reader.
/// </remarks>
public static class TrainingRequests
{
    /// <summary>
    /// A creation request that passes every data annotation and every domain rule.
    /// </summary>
    /// <param name="title">The title, which is the field a test usually needs to vary — it is
    /// what the uniqueness rule is about.</param>
    /// <param name="topics">The topics, for the facts about shelves; one default topic otherwise
    /// (ADR 0069).</param>
    /// <param name="indicativePrice">The price the trainer suggests, or none (ADR 0125).</param>
    public static CreateTrainingHttpRequest Valid(
        string title = "Valid training title",
        List<string>? topics = null,
        IndicativePriceHttpRequest? indicativePrice = null) => new()
        {
            Title = title,
            Description = "A valid training description for integration testing",
            Prerequisites = "Basic programming knowledge required",
            AcquiredSkills = "Advanced design patterns mastery",
            Topics = topics ?? ["Programming"],
            IndicativePrice = indicativePrice
        };

    /// <summary>
    /// Four hundred and fifty euros excluding VAT, at the standard Belgian rate: 544.50 with it.
    /// </summary>
    public static IndicativePriceHttpRequest AnIndicativePrice(int vatRate = 21)
        => new() { AmountExcludingVat = 450m, VatRate = vatRate };

    /// <summary>
    /// The least a trainer can save: a title, kept as a draft (ADR 0226).
    /// </summary>
    /// <param name="title">The title, the one part a draft cannot leave out.</param>
    public static CreateTrainingHttpRequest Draft(string title = "Docker basics")
        => new() { Title = title, Status = "Draft" };

    /// <summary>
    /// An edition request that passes every data annotation and every domain rule.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="prerequisites">The prerequisites, or none, which only a draft may leave out.</param>
    /// <param name="status">The status to leave the training in, or none to keep the one it has.</param>
    public static EditTrainingHttpRequest ValidEdition(
        string title = "Edited training title",
        string? prerequisites = "Basic programming knowledge required",
        string? status = null)
        => new()
        {
            Title = title,
            Description = "An edited training description for integration testing",
            Prerequisites = prerequisites,
            AcquiredSkills = "Advanced design patterns mastery",
            Topics = ["Programming"],
            Status = status
        };
}
