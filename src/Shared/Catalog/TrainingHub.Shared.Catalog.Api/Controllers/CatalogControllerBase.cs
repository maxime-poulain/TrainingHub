using TrainingHub.Shared.Api.Controllers;

namespace TrainingHub.Shared.Catalog.Api.Controllers;

/// <summary>
/// Base class for the public catalog controllers of both hosts: open to anybody, on the
/// conventional route, with the <c>[ApiController]</c> behaviors.
/// </summary>
/// <remarks>
/// A fourth base, and the first that is not about who the caller is but about the fact that there
/// is no caller. What it publishes is a read of the search index, which holds only what a visitor
/// may be shown (ADR 0050, ADR 0056, ADR 0059) — so an identity would be a question with nothing
/// to decide.
/// <para>
/// It cannot be an action on either of the other two. <see cref="ApiControllerBase"/> carries
/// <c>TrainerPolicy</c> and <see cref="AdministrationControllerBase"/> carries
/// <c>AdministratorPolicy</c>; a policy declared on an action is combined with its controller's
/// rather than replacing it, so an anonymous action hosted on either would still demand a token —
/// the same trap ADR 0054 named, arriving from the other direction.
/// </para>
/// <para>
/// What makes a caller anonymous — no 401, no 403, <c>[AllowAnonymous]</c> written out — is
/// <see cref="AnonymousControllerBase"/>'s, which this base narrows since a second context had a
/// visitor's read to serve (ADR 0128). What stays here is what only the catalog promises: a person
/// named by identifier alone, and no private member in what it answers (ADR 0070).
/// </para>
/// </remarks>
public abstract class CatalogControllerBase : AnonymousControllerBase
{
}
