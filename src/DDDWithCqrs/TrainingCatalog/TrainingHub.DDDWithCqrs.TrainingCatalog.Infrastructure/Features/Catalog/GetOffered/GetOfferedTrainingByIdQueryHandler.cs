using TrainingHub.DDDWithCqrs.TrainingCatalog.Application.Features.Catalog.GetOffered;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.TrainingCatalog.Application.Catalog;
using TrainingHub.Shared.TrainingCatalog.Application.Dtos.Training;

namespace TrainingHub.DDDWithCqrs.TrainingCatalog.Infrastructure.Features.Catalog.GetOffered;

/// <summary>
/// Answers the catalog's detail by asking the port that knows which authority owns which half.
/// </summary>
/// <remarks>
/// A pass-through, and for the same reason <c>SearchCatalogQueryHandler</c> is one. This reader
/// could open both <c>DbSet</c>s itself — the index's entry and the trainings table are the same
/// context's storage — and that is precisely what it must not do: the composition of "on offer"
/// would then exist here as well as in <see cref="ICatalogDetailQuery"/>, and two definitions of
/// it are what ADR 0056 spent nine consumers avoiding (ADR 0062).
/// </remarks>
public sealed class GetOfferedTrainingByIdQueryHandler(ICatalogDetailQuery catalogDetail)
    : IQueryHandler<GetOfferedTrainingByIdQuery, CatalogTrainingDetailDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    public async ValueTask<CatalogTrainingDetailDto?> Handle(
        GetOfferedTrainingByIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await catalogDetail.FindOfferedAsync(request.TrainingId, cancellationToken);
    }
}
