namespace TrainingHub.Translations;

/// <summary>
/// Marker for the refusals, keyed by the very codes the aggregates raise, followed by a name when one
/// code raises several sentences: <c>Training.CatalogFull</c>, <c>Training.DuplicateTitle.OwnCatalog</c>.
/// </summary>
/// <remarks>
/// The domain authors codes and stays free of this assembly (ADR 0088 pins both directions); the
/// edge that owns the HTTP answer looks the visitor's sentence up here, and falls back to the domain's
/// own English when the catalog has no entry. The neutral entries restate the authored sentences
/// verbatim, with a placeholder for each value, because the edge finds the entry of a refusal by its
/// sentence (ADR 0218).
/// </remarks>
public sealed class DomainErrorResources;
