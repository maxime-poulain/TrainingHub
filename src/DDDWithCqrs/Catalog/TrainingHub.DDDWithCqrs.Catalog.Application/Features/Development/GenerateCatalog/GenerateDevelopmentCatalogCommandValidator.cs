using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Catalog.Application.Features.Development.GenerateCatalog;

/// <summary>
/// Stands between <see cref="GenerateDevelopmentCatalogCommand"/> and its handler.
/// </summary>
/// <remarks>
/// It carries no identifier, and the bounds of the count are the contract's to declare
/// (ADR 0043), so there is nothing to ask here.
/// </remarks>
public sealed class GenerateDevelopmentCatalogCommandValidator
    : AbstractValidator<GenerateDevelopmentCatalogCommand>;
