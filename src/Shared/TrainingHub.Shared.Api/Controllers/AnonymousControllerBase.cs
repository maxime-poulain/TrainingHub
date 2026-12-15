using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TrainingHub.Shared.Api.Controllers;

/// <summary>
/// Base class for every controller anybody may call without signing in: open to anybody, on the
/// conventional route, with the <c>[ApiController]</c> behaviors.
/// </summary>
/// <remarks>
/// It was the catalog's own base until a second context had something to show a visitor: the
/// sessions a training is offered in (ADR 0128). A visitor's read belongs to the context that owns
/// the facts, and one context never references another, so the open door moved to the layer no
/// context owns — and stays one door. The catalog's base narrows it with the catalog's own rules,
/// and Scheduling's open controller derives from it directly; the proxy forwards a path without a
/// token exactly when a controller deriving from this base serves it (ADR 0062).
/// <para>
/// It declares no 401 and no 403 because it can answer neither. <c>[AllowAnonymous]</c> is
/// written out rather than left implicit: a base that says nothing about authentication reads like
/// an omission, and this one is a decision. <see langword="abstract"/> and
/// <c>[ProducesErrorResponseType(typeof(void))]</c> for the reasons <see cref="ApiControllerBase"/>
/// gives at length.
/// </para>
/// </remarks>
[AllowAnonymous]
[ApiController]
[Route("[controller]")]
[ProducesErrorResponseType(typeof(void))]
public abstract class AnonymousControllerBase : ControllerBase
{
}
