using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.GetPhoto;
using TrainingHub.Shared;
using TrainingHub.Shared.Catalog.Application.Dtos.Trainer;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Microsoft.EntityFrameworkCore;

namespace TrainingHub.DDDWithCqrs.Catalog.Infrastructure.Features.Trainers.GetPhoto;

/// <summary>
/// Handles <see cref="GetTrainerPhotoByTrainerIdQuery"/>.
/// </summary>
/// <remarks>
/// Two reads, and they cannot be one: the database knows which photo a trainer has, the object
/// store knows what it looks like. The row is loaded rather than projected because the store is
/// asked in terms of the photo itself — that is what keeps the key layout out of everything above
/// the infrastructure.
/// </remarks>
public sealed class GetTrainerPhotoByTrainerIdQueryHandler(
    TrainingContext trainingContext,
    ITrainerPhotoStore photoStore,
    ICurrentUserService currentUserService)
    : IQueryHandler<GetTrainerPhotoByTrainerIdQuery, TrainerPhotoDto?>
{
    /// <inheritdoc />
    public async ValueTask<TrainerPhotoDto?> Handle(
        GetTrainerPhotoByTrainerIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The trainer surface serves a trainer their own portrait; a visitor, or a colleague, reads
        // one through the catalog, which shows only what is on offer (ADR 0153).
        if (request.TrainerId != currentUserService.TrainerId)
        {
            return null;
        }

        var trainerId = TrainerId.Create(request.TrainerId);

        var trainer = await trainingContext.Trainers
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == trainerId, cancellationToken);

        if (trainer?.Photo is null)
        {
            return null;
        }

        var stored = await photoStore.FetchAsync(trainer.Id, trainer.Photo.PhotoId, cancellationToken);

        if (stored is null)
        {
            // The row names bytes the store does not have. That should not happen — writes go in
            // the order that prevents it — but a store is a separate system, and answering "no
            // photo" is better than answering with an error the caller cannot act on.
            return null;
        }

        return new TrainerPhotoDto(trainer.Photo.PhotoId.Value, stored.Content, stored.ContentType);
    }
}
