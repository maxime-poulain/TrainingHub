using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangePrice;

/// <summary>
/// Sets what a seat in a training session costs.
/// </summary>
/// <remarks>
/// An amount excluding VAT and a Belgian rate (ADR 0124); like the rest of what a participant was
/// promised, it freezes at the first enrollment.
/// </remarks>
public sealed class ChangeTrainingSessionPriceCommand : ICommand<Result>
{
    /// <summary>
    /// The session to describe.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The amount excluding VAT, in euros.
    /// </summary>
    public decimal AmountExcludingVat { get; init; }

    /// <summary>
    /// The VAT rate, in percent.
    /// </summary>
    public int VatRate { get; init; }

    /// <summary>
    /// The version the caller read, from <c>If-Match</c>: the change applies to it or not at all.
    /// </summary>
    public byte[] ExpectedVersion { get; init; } = [];
}

/// <summary>
/// Handles <see cref="ChangeTrainingSessionPriceCommand"/>.
/// </summary>
/// <remarks>
/// The handler builds the price; <see cref="OwnTrainingSessionChange"/> sets it on the version the
/// caller read, and refuses a session that moved since rather than overwriting it (ADR 0010).
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class ChangeTrainingSessionPriceCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ChangeTrainingSessionPriceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ChangeTrainingSessionPriceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var changeResult = await OwnTrainingSessionChange.EditAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.ExpectedVersion,
            trainingSession => Price
                .Create(request.AmountExcludingVat, request.VatRate)
                .Match(trainingSession.ChangePrice, Result.Failure),
            cancellationToken);

        return changeResult.Match(_ => Result.Success(), Result.Failure);
    }
}
