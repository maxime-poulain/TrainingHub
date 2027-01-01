# Suspension and access — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#8-suspension-and-access)

## Access during suspension

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SUS-01 | A suspended trainer keeps every read of their surface, including their standing and the administrator's reason. | Implemented | ADR 0053, ADR 0057 | `SuspendedTrainerTest.ASuspendedTrainer_KeepsEveryRead`, `SuspendedTrainerTest.ASuspendedTrainer_ReadsTheirStandingAndItsReason`, `AuthorizationRules.NoReadOrAdministrativeAction_IsBehindTheStandingPolicy` |
| SUS-02 | A suspended trainer loses every write of the trainer surface, in the Catalog and in Scheduling (sessions, attendance): an empty `403`. | Implemented | ADR 0053 | `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface`, `AuthorizationRules.EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer` |
| SUS-03 | A suspension takes away none of four writes on one's own account: erasing the account, changing the password, asking for the verification email, and choosing the language. | Implemented | ADR 0085, ADR 0090, ADR 0091, ADR 0159 | `AccountErasureTest.ASuspendedTrainer_MayStillEraseTheirAccount`, `AuthorizationRules.EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer` |
| SUS-04 | The standing is read on every guarded write, so a suspension and a reinstatement both take effect on the very next request, without signing in again. | Implemented | ADR 0053 | `SuspendedTrainerTest.AReinstatedTrainer_WritesAgainWithoutSigningInAgain` |

## Member rights and effects on training

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SUS-05 | A suspension blocks trainer writes. Trainer reads and member actions remain available (SUS-01, SUS-02). A suspended trainer can still enroll in another trainer's session, withdraw and change their seat. | Implemented | ADR 0157 | `AuthorizationRules.NoMemberAction_IsBehindTheStandingPolicy` |
| SUS-06 | The browser shows the write controls of a suspended trainer disabled, beside a banner giving the reason. This is a courtesy; the API is what refuses. | Implemented | ADR 0057 | `SuspendedTrainerTests.TheProfile_ASuspensionInForce_KeepsItsWriteControlsAndDisablesThem`, `SuspendedTrainerTests.TheBanner_ASuspensionInForce_SaysTheReasonInTheAdministratorsOwnWords` |
| SUS-07 | What a suspension does to a trainer's catalog and sessions is decided by the Catalog and by Scheduling: their trainings leave public view, and their published sessions are canceled (INT rules). | Implemented | ADR 0056, ADR 0118 | `TrainingSessionTest.ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts`, `ModerationTest.ASuspendedTrainer_ComesBackExactlyAsTheyLeft` |
