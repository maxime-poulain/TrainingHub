using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.Shared.Api.Authorization;

namespace TrainingHub.Shared.Api.Controllers;

/// <summary>
/// Base class for the controllers a member uses as a participant: behind <see cref="MemberPolicy"/>,
/// on the conventional route, with the <c>[ApiController]</c> behaviors.
/// </summary>
/// <remarks>
/// A fifth base, for the reason the third and the fourth exist. <see cref="ApiControllerBase"/>
/// carries <see cref="TrainerPolicy"/>, and a policy on an action is combined with its controller's
/// rather than replacing it, so an action a member who offers no training must reach could not be
/// hosted there. Enrolling is the first such action outside the account itself (ADR 0127): a member
/// enrolls, and a trainer enrolls too, in somebody else's session, because a trainer is a member
/// first (ADR 0126).
/// <para>
/// <see langword="abstract"/>, the 401, the 403 and <c>[ProducesErrorResponseType(typeof(void))]</c>
/// are here for the reasons <see cref="ApiControllerBase"/> gives.
/// </para>
/// </remarks>
[Authorize(Policy = MemberPolicy.Name)]
[ApiController]
[Route("[controller]")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesErrorResponseType(typeof(void))]
public abstract class MemberControllerBase : ControllerBase
{
}
