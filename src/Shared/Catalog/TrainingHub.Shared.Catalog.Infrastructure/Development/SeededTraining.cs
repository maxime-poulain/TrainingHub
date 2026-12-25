namespace TrainingHub.Shared.Catalog.Infrastructure.Development;

/// <summary>
/// One training the dataset asks the seeder to create, with the owner already decided.
/// </summary>
/// <remarks>
/// A blueprint that has been placed: it belongs to somebody and it appeared at a moment. It is on
/// offer, as every training is born (ADR 0220). The seeder reads it and calls the domain; it
/// invents nothing of its own (ADR 0079).
/// </remarks>
/// <param name="Title">What the training is called.</param>
/// <param name="Description">What it covers.</param>
/// <param name="Prerequisites">What a participant needs beforehand.</param>
/// <param name="AcquiredSkills">What a participant leaves with.</param>
/// <param name="Topics">The subjects it is filed under, spelled as the domain spells them.</param>
/// <param name="CreatedOnUtc">When it appeared, spread over the dataset's whole window.</param>
public sealed record SeededTraining(
    string Title,
    string Description,
    string Prerequisites,
    string AcquiredSkills,
    IReadOnlyList<string> Topics,
    DateTime CreatedOnUtc);
