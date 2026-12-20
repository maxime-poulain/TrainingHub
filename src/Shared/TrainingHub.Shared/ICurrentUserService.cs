namespace TrainingHub.Shared;

/// <summary>
/// Answers who is making the current request.
/// </summary>
/// <remarks>
/// A port, declared in the kernel and implemented against <c>HttpContext</c> in the API layer, so
/// that application code can ask whose request this is without depending on ASP.NET Core.
/// </remarks>
public interface ICurrentUserService
{
    /// <summary>
    /// The identity user behind the request — who signed in.
    /// </summary>
    Guid UserId { get; }

    /// <summary>Whether the account can act on behalf of the center across trainers.</summary>
    bool CanActForCenter { get; }

    /// <summary>
    /// Whether the signed-in user is somebody's trainer.
    /// </summary>
    /// <remarks>
    /// An account is a member first, and a trainer only once it asked to become one (ADR 0126). Code
    /// that a member reaches — anything not behind the trainer policy — asks this before it reads
    /// <see cref="TrainerId"/>: <c>IsTrainer &amp;&amp; session.TrainerId == TrainerId</c>. It turns
    /// true on the first request after the member became a trainer, because becoming one answers
    /// the token that says so and the session carries it from then on.
    /// </remarks>
    bool IsTrainer { get; }

    /// <summary>
    /// The trainer the signed-in user is, which is the identity the domain works in.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="UserId"/> on purpose: authentication knows about accounts, the
    /// domain knows about trainers, and conflating them is what lets one caller edit another's work.
    /// Read only where the caller is known to be a trainer — behind the trainer policy, or after
    /// <see cref="IsTrainer"/> said so: a member is nobody's trainer, and asking raises rather than
    /// answering an identifier that owns nothing.
    /// </remarks>
    Guid TrainerId { get; }
}
