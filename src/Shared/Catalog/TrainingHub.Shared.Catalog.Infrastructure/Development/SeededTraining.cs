namespace TrainingHub.Shared.Catalog.Infrastructure.Development;

/// <summary>
/// One training the dataset asks the seeder to create, with the owner already decided.
/// </summary>
/// <remarks>
/// A blueprint that has been placed: it belongs to somebody, it appeared at a moment, it suggests a
/// price, and it is in one of the three states a training can be in. The seeder reads it and calls
/// the domain; it invents nothing of its own (ADR 0079).
/// <para>
/// The state is carried as three fields rather than one closed enumeration, and they are exclusive
/// by construction — the dataset never sets two, and <c>DevelopmentDatasetTests</c> holds that. A
/// third representation of the domain's three states, declared beside the two it already has, would
/// be a set to keep in step for no benefit: this record is read by exactly one caller, which turns
/// it straight into a call to <c>CreateDraftAsync</c>, <c>Unpublish</c> or <c>Withhold</c>.
/// </para>
/// <para>
/// Two of the three end as a draft, and they are not the same one: a training its owner took back
/// is complete and was published on the day it appeared, where an unfinished draft lacks what a
/// visitor would read and never was (ADR 0226).
/// </para>
/// </remarks>
/// <param name="Title">What the training is called.</param>
/// <param name="Description">What it covers, or <see langword="null"/> while a draft has none.</param>
/// <param name="Prerequisites">What a participant needs beforehand, or <see langword="null"/>.</param>
/// <param name="AcquiredSkills">What a participant leaves with, or <see langword="null"/>.</param>
/// <param name="Topics">
/// The subjects it is filed under, spelled as the domain spells them; none for an unfinished draft.
/// </param>
/// <param name="IndicativeAmountExcludingVat">The price it suggests, in euros, excluding VAT.</param>
/// <param name="IndicativeVatRate">The VAT rate of that price, in percent.</param>
/// <param name="CreatedOnUtc">When it appeared, spread over the dataset's whole window.</param>
/// <param name="IsUnfinishedDraft">Whether its owner never finished it, nor ever published it.</param>
/// <param name="IsWithdrawnByOwner">Whether its owner took it back to a draft.</param>
/// <param name="WithholdingReason">Why the administration kept it back, or <see langword="null"/>.</param>
public sealed record SeededTraining(
    string Title,
    string? Description,
    string? Prerequisites,
    string? AcquiredSkills,
    IReadOnlyList<string> Topics,
    decimal IndicativeAmountExcludingVat,
    int IndicativeVatRate,
    DateTime CreatedOnUtc,
    bool IsUnfinishedDraft,
    bool IsWithdrawnByOwner,
    string? WithholdingReason)
{
    /// <summary>
    /// Whether this training is left on offer, which most of them are.
    /// </summary>
    public bool IsPublished => !IsUnfinishedDraft && !IsWithdrawnByOwner && WithholdingReason is null;
}
