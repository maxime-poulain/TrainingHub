using FluentValidation;

namespace TrainingHub.DDDWithCqrs.TrainingCatalog.Application.Features.Trainers.GetPhoto;

/// <summary>
/// Validates <see cref="GetTrainerPhotoByTrainerIdQuery"/>.
/// </summary>
/// <remarks>
/// The rule is stated here as well as on the HTTP contract, and the two are not duplicates of one
/// another: they answer different entry points. <c>[NotEmptyIdentifier]</c> refuses the empty
/// identifier at model binding for a caller arriving over HTTP; this rule refuses it for anything
/// that reaches <c>ICommandDispatcher</c> or <c>IQueryDispatcher</c> — an integration event
/// consumer, a background service, a scheduler, a future entry point nobody has written yet. Only
/// controllers dispatch today, so today the second guard never fires; the day that changes, nothing
/// in the code would have announced its absence, and the failure would be an exception out of
/// <c>EntityId.Create</c> rather than a named refusal (ADR 0046).
/// <para>
/// This is what ADR 0043 means by validating where the rule lives: an identifier that must name
/// something is a precondition of the message, not of the transport that happened to carry it. The
/// application layer stays agnostic of the API layer, and does not assume a boundary it cannot see
/// has already checked its inputs.
/// </para>
/// </remarks>
public sealed class GetTrainerPhotoByTrainerIdQueryValidator : AbstractValidator<GetTrainerPhotoByTrainerIdQuery>
{
    /// <summary>
    /// Refuses an empty identifier before it reaches the database.
    /// </summary>
    public GetTrainerPhotoByTrainerIdQueryValidator()
    {
        RuleFor(query => query.TrainerId).NotEmpty();
    }
}
