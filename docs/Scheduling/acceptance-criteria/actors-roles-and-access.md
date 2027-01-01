# Actors, roles and access — Scheduling scenarios

The first two scenarios check creation against Catalog ownership.
The third checks operations on an existing Session.

## AC-USR-01

**Creating a Session for an owned Training**

[USR-02 and USR-06](../business-rules/actors-roles-and-access.md#account-and-trainer-identity) distinguish the acting account from the Trainer who owns the Session.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-01 | **Given** an authenticated account linked to a trainer, **when** Scheduling creates a session, **then** the session's owner is the Catalog's `TrainerId`, not the account's `UserId`. | Implemented | ADR 0120 | `TrainingSessionApplicationServiceTests.Create_ForOnesOwnTraining_StoresADraftOfThatTrainer`, `CreateTrainingSessionCommandHandlerTests.ForOnesOwnTraining_StoresADraftOfThatTrainer` |

## AC-USR-02

**Creating a Session for another Trainer’s Training**

[USR-06](../business-rules/actors-roles-and-access.md#account-and-trainer-identity) identifies the Trainer. [USR-10 and USR-11](../business-rules/actors-roles-and-access.md#session-ownership-and-access) describe the ownership boundary. This scenario checks disclosure before a Session exists.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-02 | **Given** a training that belongs to another trainer, **when** a trainer tries to create a session of it, **then** the request is refused with the code `NotFound`, exactly as for a training that does not exist, so the training's existence is not revealed. | Implemented | ADR 0120, ADR 0122 | `TrainingSessionApplicationServiceTests.Create_ForSomebodyElsesTraining_IsNotFound`, `CreateTrainingSessionCommandHandlerTests.ForSomebodyElsesTraining_IsNotFound_AndStoresNothing`, `TrainingSessionTest.ASession_ForSomebodyElsesTraining_OrForNone_IsRefused` |

## AC-ACC-01

**Accessing another Trainer’s Session**

[USR-10 and USR-11](../business-rules/actors-roles-and-access.md#session-ownership-and-access) apply even when the caller knows the current version.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ACC-01 | **Given** another trainer's session whose identifier is known, **when** an active trainer reads it, plans in it, describes, publishes, unpublishes, cancels or discards it, or moves, removes or reschedules one of its occurrences, **then** every request answers not found (404), even with the owner's current version, and the session does not change. | Implemented | ADR 0122, #174 | `TrainingSessionTest.SomebodyElsesSession_IsNotFound_WhateverIsAskedOfIt`, `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
