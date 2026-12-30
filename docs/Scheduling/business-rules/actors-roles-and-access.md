# Actors, roles and access — Scheduling rules

Start with the account that acts and the Trainer responsible for the Session.
For account policies, see [Identity & Access](../../functional/identity-and-access-rules.md).
For the scope of a replacement assignment, see [USR-07](../../functional/scheduling-rules.md#1-identity-members-and-trainers).

## Account and Trainer identity

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| USR-01 | An existing account is identified by the kernel's `UserId`. | Implemented | ADR 0112 | `AccountIdentifierRules.TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse` |
| USR-02 | `UserId` names the account that acts, never the trainer as a business party. | Implemented | ADR 0120 | `AccountIdentifierRules.NoSchedulingType_NamesATrainerByAnAccount` |
| USR-03 | A participant is identified by the `UserId` of their member account; there is no `MemberId`. `Enrollment.Participant` is a `UserId`. | Implemented | ADR 0126, ADR 0127, #178, #179 | `AccountIdentifierRules.TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse` |
| USR-04 | One user can be both a member (a participant) and a trainer: a trainer remains a member. | Implemented | ADR 0126, #178, #179 | `EnrollmentDomainServiceTests.EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled` |
| USR-05 | A trainer is a natural person who manages their own trainings. The Catalog owns the concept of trainer. | Implemented | — | — |
| USR-06 | A session is delivered by a trainer, not by an Identity account: it names its trainer with Scheduling's own `TrainerId`, whose value is the Catalog's. | Implemented | ADR 0120 | `AccountIdentifierRules.NoSchedulingType_NamesATrainerByAnAccount` |
| USR-14 | A person's first and last name belong to the account (`AccountName`), not to the trainer. The name is read where it is stored, when it is needed, and never copied onto an enrollment: the participant list and the notices read the current name. The one exception is the trainer: a notice greets a trainer, and the reminder names them, by their public name in the Catalog (`Trainer.Name`), read through `ITrainerAccountQuery`; only their address and language come from the account. | Implemented | ADR 0126, ADR 0127, #178, #179 | `EnrollmentApplicationServiceTests.Roster_ListsWhoHoldsASeat_ByName`, `ParticipantAccountQueryTests.TheAccountsHoldingASeat_AnswerWithTheirAddressNameAndLanguage` |

## Membership and enrollment

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| USR-08 | Registering opens a **member** account, and nothing else. A member becomes a trainer by choice, once, through `POST /Auth/become-trainer`; a second request answers `409`. Nobody goes back to being a plain member: only erasing the account ends it. | Implemented | ADR 0126, #178 | `MemberTest.Register_AsAMember_AnswersTheAccount_AndReadsItBack`, `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |
| USR-09 | A trainer can take part in another trainer's session as a member. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled` |
| USR-13 | A member follows trainings; a trainer offers them. What a member does with their own account (address verification, reading `GET /Auth/me`, erasure, enrolling in a session) is guarded by `MemberPolicy`, not `TrainerPolicy`; the enrollment controllers derive from `MemberControllerBase`. The account's language and password are open to every signed-in account, an administrator's included (POL-12). | Implemented | ADR 0126, ADR 0127, ADR 0160, ADR 0206, #178, #179 | `MemberRules.AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors` |
| USR-15 | A trainer does not enroll in their own session (`Enrollment.OwnSession`); see ENR-17. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheSessionsOwnTrainer_IsRefused` |

## Session ownership and access

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| USR-10 | A session is private to its trainer: only they read all of it and change it. Exceptions: anybody reads the public subset of an offered session (ENR-22), and a member reads the session of their own enrollments (ENR-23). Invited colleagues see selected teaching times. Administrators may manage invitations but cannot accept (USR-07). | Implemented | ADR 0122, ADR 0128 | `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard`, `TrainingSessionTest.TheSessionsOfATraining_AreReadByItsTrainerAlone`, `EnrollmentTest.AVisitor_ReadsTheOffer_AndAMember_ReadsWhatTheyEnrolledIn` |
| USR-11 | Another trainer's session is "not found" (404) for every operation, never "forbidden" (403): a 403 would reveal that the session exists. | Implemented | ADR 0122 | `TrainingSessionTest.SomebodyElsesSession_IsNotFound_WhateverIsAskedOfIt`, `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard` |
| USR-12 | A suspended trainer keeps reading their sessions and loses every write (403). | Implemented | ADR 0053 | `AuthorizationRules.EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer`, `AuthorizationRules.NoReadOrAdministrativeAction_IsBehindTheStandingPolicy` |
| USR-16 | The trainer's session and attendance operations need the trainer policy, and their writes an active trainer. The enrollment operations need the member policy: any signed-in account but an administrator's; a suspended trainer still enrolls, withdraws and changes seat in another trainer's session, on purpose (SUS-05, ADR 0157). Anybody reads the offer; an anonymous enrollment answers 401. | Implemented | ADR 0053, ADR 0062, ADR 0126, ADR 0127, ADR 0128, ADR 0157 | `SessionPoliciesTests.TheMemberPolicy_GrantsEveryAccountButAnAdministrators`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors`, `EnrollmentTest.AnEnrollment_IsRefused_ForEachReasonTheModelGives` |

See the [creation and access scenarios](../acceptance-criteria/actors-roles-and-access.md)
and the [Enrollment rules](../../functional/scheduling-rules.md#8-enrollment-and-withdrawal)
for self-enrollment, public offers and a Member’s own Enrollments.

[All Scheduling rules](../05-business-rules.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
