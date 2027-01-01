# Roles and authorization policies — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#7-roles-and-authorization-policies)

## Roles and policies

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| POL-01 | One role exists: `Administrator`. No endpoint grants a role. Development grants it through a seeder (ADM-02), and every other environment through a database operation. | Implemented | ADR 0051 | `AdministratorSeedExtensionsTests.TheConfiguredAccount_IsGrantedTheRole`, `AuthorizationRules.NoInnerLayer_NamesARole` |
| POL-02 | Seven policies decide who may call what. The five that read the account alone are declared and registered in `TrainingHub.Shared.Api`: `Member`, `Account`, `Trainer`, `VerifiedTrainer`, `Administrator`. `TrainingOwner` and `ActiveTrainer` need the Catalog's rows to answer, and the Catalog registers them. Both hosts register all seven. | Implemented | ADR 0051, ADR 0053, ADR 0090, ADR 0126, ADR 0160, ADR 0109 | `PolicyRegistrationTests.TheFivePolicies_AreAllRegistered` |

### Policy matrix

| Policy | Demands | Carried by |
|---|---|---|
| `Account` | signed in, whoever the caller is | `POST /Auth/change-password` (ADR 0160) and `PUT /Auth/language` (ADR 0206) |
| `Member` | signed in, and not in the `Administrator` role | `MemberControllerBase` (enrollments), and at each action on one's own account under `/Auth` that `Account` does not open: `me`, `resend-verification`, `erase-account`, `become-trainer` |
| `Trainer` | a `trainer_id` claim | `ApiControllerBase`: the Trainer, Training, TrainingSession and Attendance controllers |
| `ActiveTrainer` | a trainer who is not suspended (other callers pass) | named at every write of the trainer surface, never at a read or an administrative action |
| `TrainingOwner` | the caller owns the training the route names; a training that does not exist passes, so the action answers `404` | five write actions of the Training controller |
| `VerifiedTrainer` | a trainer whose address is proven (other callers pass) | `POST /Training` alone |
| `Administrator` | the `Administrator` role | `AdministrationControllerBase`: forty-two actions under `/Administration` |

## Enforcement and exceptions

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| POL-03 | A member keeps every action on their own account; an administrator is refused all of them but changing their own password and choosing their language (POL-12). | Implemented | ADR 0126, ADR 0160, ADR 0206 | `MemberRules.AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors`, `MemberTest.AnAdministrator_CannotBecomeATrainer`, `MemberTest.AnAdministrator_IsRefusedTheOtherDoorsOfAMember` |
| POL-04 | The trainer surface is refused (`403`) to anybody without `trainer_id`: a member or an administrator. | Implemented | ADR 0051, ADR 0126 | `PolicyRegistrationTests.TheTrainerPolicy_DemandsTheTrainerClaim`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors`, `AdministratorTest.AnAdministrator_IsRefusedTheTrainerSurface` |
| POL-05 | On owner-only routes, an active trainer who reads or writes another trainer's training receives `404`. A suspended trainer receives `403` on writes even if the ownership check also fails (SUS-02). | Implemented | ADR 0051, ADR 0053, ADR 0152 | `TrainingLifecycleTest.Edit_AsNonOwner_Returns404`, `OwnTrainingsTest.TrainingById_BelongingToAnotherTrainer_IsNotFound`, `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface` |
| POL-06 | Once the caller passes the route’s role and standing checks, the ownership guard hides another trainer’s session with `404` (USR-11). A suspended trainer attempting a trainer write receives `403` before that guard runs (SUS-02). | Implemented | ADR 0122 | `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard` |
| POL-07 | Protected routes return `401` without a body for a missing or invalid token. A policy refusal returns `403` without a body unless ownership is the only failed requirement. In that case the API returns `404` with Problem Details (POL-05). | Implemented | ADR 0011, ADR 0152 | `AdministratorTest.AnAnonymousCaller_IsStillRefusedWithUnauthorized`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `TrainingLifecycleTest.Edit_AsNonOwner_Returns404` |
| POL-08 | Some routes need no token: register, login, forgot-password, reset-password, verify-email, everything under `/Catalog`, everything under `/OfferedSession`, everything under `/Review`, and `/CommentReport`, where anybody reports a comment (ENR-115). | Implemented | ADR 0062, ADR 0128, ADR 0222, ADR 0223 | `AnonymousAccessRules.TheProxysAnonymousPaths_AreExactlyTheApisAnonymousControllers` |
| POL-09 | Every controller derives from one of six bases that fix its authority: trainer (`ApiControllerBase`), member (`MemberControllerBase`), administrator (`AdministrationControllerBase`), anybody (`AnonymousControllerBase`, `CatalogControllerBase`), or per action (`AuthControllerBase`). | Implemented | ADR 0062, ADR 0054 | `HttpBoundaryRules.EveryController_DerivesFromOneOfTheSixSharedBases` |
| POL-10 | Authorization is decided at the API and nowhere else: no use case and no domain type names a role. No action sits behind both the trainer and the administrator authority, because such an action would be reachable by nobody. | Implemented | ADR 0051, ADR 0054 | `AuthorizationRules.NoInnerLayer_NamesARole`, `AuthorizationRules.NoAction_IsBehindBothAuthoritiesAtOnce` |
| POL-11 | The browser asks the API's own questions. Its `Member`, `Trainer` and `Account` policies mirror the API's, and every administration page demands the role. | Implemented | ADR 0078, ADR 0126, ADR 0160 | `SessionPoliciesTests.TheMemberPolicy_GrantsEveryAccountButAnAdministrators`, `AuthorizationRules.TheBrowsersTrainerDoors_AskTheApisOwnQuestion`, `SessionPoliciesTests.TheAccountPolicy_GrantsEverySignedInAccount_TheAdministratorsIncluded` |
| POL-12 | The `Account` policy asks only for a signed-in caller. It guards two actions, changing one's own password and choosing the language one's account is written to in, and one page, `/password`: the two doors of an account an administrator shares with the members. The language is chosen from the selector, which is open to anybody (LNG-04). | Implemented | ADR 0160, ADR 0206 | `MemberRules.AnAdministrator_SharesTwoDoorsOfAnAccount_AndNoOther`, `MemberTest.AnAdministrator_IsRefusedTheOtherDoorsOfAMember`, `PolicyRegistrationTests.TheAccountPolicy_DemandsASignedInCallerAlone` |
