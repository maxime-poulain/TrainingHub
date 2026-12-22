using System.Reflection;
using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Catalog.Api.Authorization;
using TrainingHub.Shared.Api.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Extensions;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Where the answer to "who is allowed" is written down (ADR 0051).
/// </summary>
/// <remarks>
/// The administration is a second authority over the same model, not a second context, and the
/// whole weight of that decision rests on authorization staying at the boundary. The moment a use
/// case asks which role is calling, the difference stops being authorization and becomes a branch
/// in the model — and the application layer, which does not depend on the API, would have to grow a
/// notion of caller to support it.
/// </remarks>
public sealed class AuthorizationRules
{
    /// <summary>
    /// The boundaries: the two hosts, the API libraries, the front end. These decide who may
    /// call what, and they are the only ones allowed to say so.
    /// </summary>
    private static readonly string[] BoundaryPrefixes =
    [
        "src/Shared/TrainingHub.Shared.Api/",
        "src/Shared/Catalog/TrainingHub.Shared.Catalog.Api/",
        "src/DDD/Catalog/TrainingHub.DDD.Catalog.Api/",
        "src/DDDWithCqrs/Catalog/TrainingHub.DDDWithCqrs.Catalog.Api/",
        "src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Api/",
        "src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Api/",
        "src/DDDWithCqrs/Scheduling/TrainingHub.DDDWithCqrs.Scheduling.Api/",
        "src/DDD/TrainingHub.DDD.Host/",
        "src/DDDWithCqrs/TrainingHub.DDDWithCqrs.Host/",
        "src/Web/"
    ];

    /// <summary>
    /// The vocabulary of authorization, in the forms an inner layer would reach for.
    /// </summary>
    /// <remarks>
    /// Narrow on purpose. <c>IdentityRoles.</c> carries its dot so that the framework's own
    /// <c>IdentityRole&lt;Guid&gt;</c> — which the identity <c>DbContext</c> legitimately names —
    /// is not mistaken for this repository's constant. The quoted literal catches the copy that
    /// bypasses the constant, which is the version somebody actually writes in a hurry.
    /// </remarks>
    private static readonly string[] RoleVocabulary =
    [
        "IdentityRoles.",
        "\"Administrator\"",
        "AdministratorPolicy",
        "ClaimTypes.Role",
        "RequireRole",
        "[Authorize"
    ];

    /// <summary>
    /// No inner layer, names a role.
    /// </summary>
    /// <remarks>
    /// Stated by exclusion rather than by listing the inner projects: a project added under
    /// <c>src/</c> tomorrow is inner until somebody says otherwise, which is the direction that
    /// fails safely. A list of inner layers would leave the new one unwatched and silent.
    /// <para>
    /// Read off the source, because the claim is about what a file <em>says</em>. A string literal
    /// leaves nothing in the metadata to reflect over, and the literal is the form this rule most
    /// needs to catch.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0051",
        "the application layer never names a role: it does not depend on the API, and a use case " +
        "that asked who is calling would have to")]
    public void NoInnerLayer_NamesARole() =>
        SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(file => file.StartsWith("src/", StringComparison.Ordinal))
            .Where(file => !BoundaryPrefixes.Any(prefix => file.StartsWith(prefix, StringComparison.Ordinal)))
            .Where(file => !SourceTree.IsGenerated(Path.Combine(
                SourceTree.RepositoryRoot, file.Replace('/', Path.DirectorySeparatorChar))))
            .Selected("inner-layer source file")
            .SelectMany(file => RoleVocabulary
                .Where(term => SourceTree
                    .ReadText(Path.Combine(
                        SourceTree.RepositoryRoot, file.Replace('/', Path.DirectorySeparatorChar)))
                    .Contains(term, StringComparison.Ordinal))
                .Select(term =>
                    $"'{file}' names '{term}'. Who may call a use case is decided at the API, by a " +
                    "policy, and nowhere else — an inner layer that knows about roles is an " +
                    "administration turning into a model of its own (ADR 0051)"))
            .ShouldHold();

    /// <summary>
    /// The policies that demand a trainer, and which an administrator therefore cannot satisfy.
    /// </summary>
    private static readonly string[] TrainerBoundPolicies =
    [
        TrainerPolicy.Name,
        TrainingOwnerPolicy.Name
    ];

    /// <summary>
    /// No action, is behind both authorities at once.
    /// </summary>
    /// <remarks>
    /// The trap ADR 0054 exists to close, and it is silent: a policy declared on an action does not
    /// replace its controller's, it is added to it. Writing
    /// <c>[Authorize(Policy = AdministratorPolicy.Name)]</c> on an action of a controller deriving
    /// from <c>ApiControllerBase</c> compiles, routes, publishes a perfectly ordinary operation, and
    /// answers <c>403</c> to every caller in the system — the administrator for want of a
    /// <c>trainer_id</c>, the trainer for want of the role. Nothing fails at start-up, and the only
    /// symptom is a refusal that looks exactly like a correct one.
    /// <para>
    /// Read off the metadata rather than the source, because inheritance is the whole point: the
    /// offending action would carry one attribute and inherit the other, and neither file would look
    /// wrong on its own.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0054",
        "an administrative action lives on the administrative base, because a policy on an action " +
        "is added to its controller's rather than replacing it")]
    public void NoAction_IsBehindBothAuthoritiesAtOnce() =>
        Solution.Hosts
            .SelectMany(host => host.DeclaredTypes())
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(action => action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
                .Select(action => (Controller: controller, Action: action)))
            .Selected("action")
            .Select(entry => (entry.Controller, entry.Action, Policies: PoliciesInForce(entry.Controller, entry.Action)))
            .Where(entry => entry.Policies.Contains(AdministratorPolicy.Name)
                            && entry.Policies.Overlaps(TrainerBoundPolicies))
            .Select(entry =>
                $"{entry.Controller.Name}.{entry.Action.Name} is behind {string.Join(" and ", entry.Policies)}. " +
                "Those are combined, not chosen between, so the action is reachable by nobody: an " +
                "administrator carries no trainer_id and a trainer carries no role. Move it to a " +
                "controller deriving from AdministrationControllerBase (ADR 0054)")
            .ShouldHold();

    /// <summary>
    /// Every requirement of ownership, is answered as not found when it is refused.
    /// </summary>
    /// <remarks>
    /// A requirement of ownership is recognized by what its handler asks: an owner query, such as
    /// <c>ITrainingOwnerQuery</c>. The requirement it decides must carry
    /// <see cref="IOwnershipRequirement"/>, and the host must answer it through
    /// <see cref="OwnershipConcealingResultHandler"/>; either missing, and a stranger learns from a
    /// <c>403</c> that the identifier names something (ADR 0152).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0152",
        "a write to somebody else's training is answered as not found, as a read of it already is")]
    public void EveryRequirementOfOwnership_IsAnsweredAsNotFound()
    {
        var unconcealed = Solution.ApiLibraries.DeclaredTypes()
            .Where(type => !type.IsAbstract && DecidedRequirement(type) is not null)
            .Where(handler => handler.GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => parameter.ParameterType.Name.EndsWith("OwnerQuery", StringComparison.Ordinal)))
            .Selected("authorization handler that asks whose a resource is")
            .Select(handler => (Handler: handler, Requirement: DecidedRequirement(handler)!))
            .Where(entry => !typeof(IOwnershipRequirement).IsAssignableFrom(entry.Requirement))
            .Select(entry =>
                $"{entry.Handler.Name} asks whose a resource is, and the requirement it decides, " +
                $"{entry.Requirement.Name}, does not carry IOwnershipRequirement: its refusal leaves as a " +
                "403, which tells a stranger the identifier names something (ADR 0152)");

        var resultHandlers = AuthorizationExtensions.AddApiAuthorization(new ServiceCollection())
            .Where(service => service.ServiceType == typeof(IAuthorizationMiddlewareResultHandler))
            .Select(service => service.ImplementationType)
            .ToList();

        unconcealed
            .Concat(resultHandlers.SequenceEqual([typeof(OwnershipConcealingResultHandler)])
                ? []
                : [$"AddApiAuthorization registers [{string.Join(", ", resultHandlers.Select(type => type?.Name))}] " +
                   "as the result handler of authorization, where OwnershipConcealingResultHandler alone " +
                   "answers a refused ownership as not found (ADR 0152)"])
            .ShouldHold();
    }

    /// <summary>The requirement an authorization handler decides, or <see langword="null"/>.</summary>
    private static Type? DecidedRequirement(Type type)
    {
        for (var candidate = type.BaseType; candidate is not null; candidate = candidate.BaseType)
        {
            if (candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(AuthorizationHandler<>))
            {
                return candidate.GetGenericArguments()[0];
            }
        }

        return null;
    }

    /// <summary>
    /// No member action, is behind the standing policy.
    /// </summary>
    /// <remarks>
    /// A suspension takes away the trainer surface's writes and nothing a member does: a suspended
    /// trainer still enrolls, withdraws and changes seat in another trainer's session, and still
    /// acts on their own account (ADR 0053, ADR 0157). <c>ActiveTrainerPolicy</c> on a member action
    /// would take that away one endpoint at a time, so the rule reads every action of a controller
    /// deriving from <c>MemberControllerBase</c>.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0157",
        "a suspension takes away the trainer surface and nothing a member does")]
    public void NoMemberAction_IsBehindTheStandingPolicy() =>
        Solution.Hosts
            .SelectMany(host => host.DeclaredTypes())
            .Where(type => typeof(MemberControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(action => action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
                .Select(action => (Controller: controller, Action: action)))
            .Selected("member action")
            .Where(entry => PoliciesInForce(entry.Controller, entry.Action).Contains(ActiveTrainerPolicy.Name))
            .Select(entry =>
                $"{entry.Controller.Name}.{entry.Action.Name} is a member action behind ActiveTrainerPolicy: a " +
                "suspension would take it from a suspended trainer, who keeps everything a member does (ADR 0157)")
            .ShouldHold();

    /// <summary>
    /// The verbs that change something. Everything else is a read, and a suspended trainer keeps it.
    /// </summary>
    private static readonly string[] WritingVerbs = ["POST", "PUT", "PATCH", "DELETE"];

    /// <summary>
    /// Every write of the trainer surface, is refused to a suspended trainer.
    /// </summary>
    /// <remarks>
    /// The rule ADR 0053 needs in order to stay true after the commit that builds it. Its decision
    /// is a table — every read kept, every write refused — and a table is exactly the kind of claim
    /// that decays one endpoint at a time: the next write added to the trainer surface will be
    /// written by somebody reading a neighboring action, and the neighbor that gets copied is
    /// whichever one they opened first.
    /// <para>
    /// Stated over the verb rather than over a list of route names, so that an endpoint added
    /// tomorrow is covered the day it appears rather than the day somebody remembers this rule.
    /// Read off the metadata for the same reason <c>NoAction_IsBehindBothAuthoritiesAtOnce</c> is:
    /// the policy a write is held to is partly inherited, and neither file looks wrong alone.
    /// </para>
    /// <para>
    /// The administrative surface is excluded because it is not the trainer's: an administrator is
    /// nobody's trainer, carries no standing, and suspending one is not a thing this product can do.
    /// </para>
    /// <para>
    /// Three writes are exempted by name, and each exemption is an amendment rather than a hole:
    /// ADR 0085 amends ADR 0053 so that erasing the account is a write a suspension does not
    /// take away — the right to leave outlives the sanction, and the withheld trainings die with
    /// the account — ADR 0090 adds asking for the verification email, because proving an
    /// address grants nothing a suspension withholds and the proof will be wanted the day the
    /// sanction lifts, and ADR 0091 adds choosing the language the account is written to in, for
    /// the sharpest version of the same argument: the notices a suspension produces are the ones
    /// this preference decides the language of, so taking it away would refuse a sanctioned
    /// trainer the ability to read the sanction. All three sit below the trainer surface since
    /// ADR 0126, the first two behind <c>MemberPolicy</c> and the language behind
    /// <c>AccountPolicy</c> (ADR 0206), deliberately, and pinning them here is what keeps the next reader from "fixing" them into
    /// the refusal the records argue against.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0053",
        "a suspended trainer keeps every read and loses every write, and the refusal is at the " +
        "boundary rather than in the domain")]
    public void EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer() =>
        Solution.Hosts
            .SelectMany(host => host.DeclaredTypes())
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Select(action => (Controller: controller, Action: action, Verbs: Verbs(action)))
                .Where(entry => entry.Verbs.Overlaps(WritingVerbs)))
            .Selected("writing action")
            .Where(entry => !TheWritesASuspensionKeeps.Contains(entry.Action.Name))
            .Select(entry => (entry.Controller, entry.Action, Policies: PoliciesInForce(entry.Controller, entry.Action)))
            .Where(entry => entry.Policies.Contains(TrainerPolicy.Name)
                            && !entry.Policies.Contains(ActiveTrainerPolicy.Name))
            .Select(entry =>
                $"{entry.Controller.Name}.{entry.Action.Name} writes on the trainer surface and is " +
                $"not behind {ActiveTrainerPolicy.Name}. A suspended trainer would reach it, and the " +
                "refusal ADR 0053 puts at the boundary would exist for every other write but this one")
            .ShouldHold();

    /// <summary>
    /// The actions ADR 0085, ADR 0090 and ADR 0091 exempt from ADR 0053's table: leaving, proving
    /// the address, and choosing the language — the three writes a suspension does not take away.
    /// </summary>
    private static readonly IReadOnlySet<string> TheWritesASuspensionKeeps =
        new HashSet<string>(StringComparer.Ordinal) { "EraseAccount", "ResendVerification", "SetLanguage" };

    /// <summary>
    /// No read, and no administrative action, is behind the standing policy.
    /// </summary>
    /// <remarks>
    /// The other half of ADR 0053's sentence, and the half that is easy to lose by being helpful.
    /// Moving the policy onto <c>ApiControllerBase</c> would guard every write in one line and take
    /// the suspended trainer's own profile and catalog away from them at the same time — the
    /// alternative that record rejected by name, because "their trainings exist, they are theirs,
    /// and hiding them from their owner serves nobody".
    /// <para>
    /// The administrative surface is refused it for a different reason: an administrator is nobody's
    /// trainer and carries no standing, so the policy would be asking a question about them that has
    /// no answer.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0053",
        "keeping the reads is not a softening of the sanction; it is what makes the sanction " +
        "accountable")]
    public void NoReadOrAdministrativeAction_IsBehindTheStandingPolicy() =>
        Solution.Hosts
            .SelectMany(host => host.DeclaredTypes())
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Select(action => (Controller: controller, Action: action, Verbs: Verbs(action)))
                .Where(entry => entry.Verbs.Count > 0))
            .Selected("routed action")
            .Select(entry => (entry.Controller, entry.Action, entry.Verbs,
                Policies: PoliciesInForce(entry.Controller, entry.Action)))
            .Where(entry => entry.Policies.Contains(ActiveTrainerPolicy.Name))
            .Where(entry => !entry.Verbs.Overlaps(WritingVerbs)
                            || entry.Policies.Contains(AdministratorPolicy.Name))
            .Select(entry =>
                $"{entry.Controller.Name}.{entry.Action.Name} is behind {ActiveTrainerPolicy.Name} " +
                "and should not be: a suspended trainer keeps every read, and an administrator has " +
                "no standing for the policy to ask about (ADR 0053)")
            .ShouldHold();

    /// <summary>Where the browser's own vocabulary is written, and the guarded page families.</summary>
    private const string SessionClaimsFile =
        "src/Web/TrainingHub.Blazor.Client/Authorization/SessionClaims.cs";

    private const string SessionPoliciesFile =
        "src/Web/TrainingHub.Blazor.Client/Authorization/SessionPolicies.cs";

    private const string SessionRolesFile =
        "src/Web/TrainingHub.Blazor.Client/Authorization/SessionRoles.cs";

    private const string TrainerPages =
        "src/Web/TrainingHub.Blazor.Client/Pages/Trainings/";

    private const string ProfilePages =
        "src/Web/TrainingHub.Blazor.Client/Pages/Profile/";

    private const string AdministrationPages =
        "src/Web/TrainingHub.Blazor.Client/Pages/Administration/";

    /// <summary>
    /// The browser's trainer doors, ask the API's own question.
    /// </summary>
    /// <remarks>
    /// Three claims in one, because they are one decision. The browser cannot reference the API's
    /// assembly — it takes the generated clients and nothing else, and reaching for
    /// <c>TrainerClaims</c> would invert the dependency the boundary exists to keep — so the claim
    /// name and the policy name are written twice. That is safe exactly as long as something holds
    /// the two copies equal, and this is that something: the strings are compared to the constants
    /// the API itself registers its policy with.
    /// <para>
    /// The other two halves are structural rather than textual, so a page added tomorrow is
    /// covered without anybody remembering this rule: every routed page of the trainer's two
    /// families carries the policy, and every routed page of the administration carries the role.
    /// The defect this record answers was precisely an asymmetry between those two families —
    /// the administration guarded its pages, the trainer's space did not, and an administrator
    /// walked into a surface the API refuses them.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0078",
        "the browser asks the same question the API asks — is this caller somebody's trainer — " +
        "and the doors it offers are the doors that open")]
    public void TheBrowsersTrainerDoors_AskTheApisOwnQuestion() =>
        Doors()
            .Selected("browser door")
            .Where(door => !SourceTree.ReadText(Absolute(door.File))
                .Contains(door.Needle, StringComparison.Ordinal))
            .Select(door => door.Complaint)
            .ShouldHold();

    /// <summary>
    /// Every place the browser has to agree with the API, and what it has to say there.
    /// </summary>
    /// <remarks>
    /// Two kinds, one shape. The three vocabulary files must each carry the API's own string,
    /// because the browser writes those names again rather than referencing the assembly that
    /// declares them. The routed pages must each carry their family's guard, which is the half
    /// that keeps working when somebody adds a page next year without reading this.
    /// </remarks>
    private static IEnumerable<(string File, string Needle, string Complaint)> Doors()
    {
        yield return Vocabulary(SessionClaimsFile, TrainerClaims.TrainerId, "the claim the API mints");
        yield return Vocabulary(SessionPoliciesFile, TrainerPolicy.Name, "the policy the API registers");
        yield return Vocabulary(SessionRolesFile, IdentityRoles.Administrator, "the role the API grants");

        foreach (var page in Guarded(TrainerPages, "[Authorize(Policy = ", "the trainer's own space")
                     .Concat(Guarded(ProfilePages, "[Authorize(Policy = ", "the trainer's own space"))
                     .Concat(Guarded(AdministrationPages, "[Authorize(Roles = ", "the administration")))
        {
            yield return page;
        }
    }

    private static (string File, string Needle, string Complaint) Vocabulary(
        string file, string expected, string what) =>
        (file, $"\"{expected}\"",
            $"'{file}' does not declare '{expected}', which is {what}. The browser writes these " +
            "names again because it cannot reference the API's assembly, and a copy nothing " +
            "compares is a copy that drifts in silence (ADR 0078)");

    /// <summary>
    /// Every routed page of a family, with the guard its family carries.
    /// </summary>
    /// <remarks>
    /// Routed pages only: a dialog or a partial has no address to be refused at, and demanding an
    /// attribute of one would be asking a component to authorize a caller who never arrived.
    /// </remarks>
    private static IEnumerable<(string File, string Needle, string Complaint)> Guarded(
        string folder, string guard, string family) =>
        Directory.EnumerateFiles(Absolute(folder), "*.razor", SearchOption.AllDirectories)
            .Where(page => SourceTree.ReadText(page).Contains("@page ", StringComparison.Ordinal))
            .Select(SourceTree.Relative)
            .Select(page => (page, guard,
                $"'{page}' is a routed page of {family} and carries no '{guard}'. A bare " +
                "[Authorize] asks only whether somebody is signed in, which is how an " +
                "administrator walked into the trainer's surface and met a 403 (ADR 0078)"));

    private static string Absolute(string relative) =>
        Path.Combine(SourceTree.RepositoryRoot, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The HTTP verbs an action answers to, its own and its route attribute's.</summary>
    private static IReadOnlySet<string> Verbs(MethodInfo action) =>
        action.GetCustomAttributes<HttpMethodAttribute>(inherit: true)
            .SelectMany(attribute => attribute.HttpMethods)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Participant exclusion has separate trainer and center routes. Correction belongs to the center alone.</summary>
    [Fact]
    [ArchitectureRule("0181",
        "exclusion requires the active member trainer or the administration, and only the administration corrects it")]
    public void ExclusionAndCorrection_RequireTheIntendedAuthority()
    {
        foreach (var controller in new[]
                 {
                     typeof(DDD.Scheduling.Api.Controller.TrainingSessionController),
                     typeof(DDDWithCqrs.Scheduling.Api.Controller.TrainingSessionController)
                 })
        {
            foreach (var name in new[] { "ExcludeEnrollmentAsync", "RecordReprimandAsync", "RecordExclusionDocumentAsync" })
            {
                var policies = PoliciesInForce(controller, controller.GetMethod(name)!);
                policies.Should().Contain(ActiveTrainerPolicy.Name);
                policies.Should().Contain(MemberPolicy.Name);
            }

            controller.GetMethod("CorrectReprimandAsync").Should().BeNull();
            controller.GetMethod("ReinstateEnrollmentAsync").Should().BeNull();
        }

        foreach (var controller in new[]
                 {
                     typeof(DDD.Scheduling.Api.Controller.EnrollmentAdministrationController),
                     typeof(DDDWithCqrs.Scheduling.Api.Controller.EnrollmentAdministrationController)
                 })
        {
            foreach (var name in new[] { "ExcludeEnrollmentAsAdministratorAsync", "ReinstateEnrollmentAsync", "GetDisciplineCasesAsync",
                         "RecordReprimandAsAdministratorAsync", "RecordExclusionDocumentAsAdministratorAsync", "CorrectReprimandAsync" })
            {
                PoliciesInForce(controller, controller.GetMethod(name)!).Should().Contain(AdministratorPolicy.Name);
            }
        }
    }

    /// <summary>
    /// Every policy an action is held to: its own, and every one it inherits from its controller.
    /// </summary>
    private static IReadOnlySet<string> PoliciesInForce(Type controller, MethodInfo action) =>
        controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
            .Concat(action.GetCustomAttributes<AuthorizeAttribute>(inherit: true))
            .Select(attribute => attribute.Policy)
            .Where(policy => !string.IsNullOrEmpty(policy))
            .ToHashSet(StringComparer.Ordinal)!;
}
