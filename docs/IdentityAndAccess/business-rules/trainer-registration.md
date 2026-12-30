# Becoming a trainer — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#3-becoming-a-trainer)

## Creating the Trainer

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| TRN-01 | `POST /Auth/become-trainer` is the one way a trainer comes into being; `POST /Trainer` does not exist. Any member may call it. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `MemberRules.AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser` |
| TRN-02 | HTTP checks each public name for 2 to 50 characters before trimming and returns field errors on a length violation. The domain checks the trimmed names and the trainer's contact address. A trainer starts without a bio. A domain refusal answers `400` with `Trainer.InvalidFirstname`, `Trainer.InvalidLastname` or `Trainer.InvalidEmail`, and the member stays a member. | Implemented | ADR 0126, ADR 0043 | `MemberTest.ARefusedContactAddress_LeavesTheMemberAMember`, `AuthTest.BecomingATrainer_WithoutABio_AnswersANullBio` |
| TRN-03 | Success answers `201` with `Location: /Trainer/me` and a body holding the trainer's identifier and a fresh token that names the trainer. The token is issued as sign-in issues one, with the same lifetime. The token held before still names no trainer. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `AuthTest.BecomingATrainer_PublishesALocationThatServesTheTrainer` |
| TRN-04 | An account becomes a trainer once. A second request answers `409` ("This account already offers trainings."). The store is asked, not the token, and a unique index on the trainer's account settles two requests that race; the loser gets the same `409`. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |
| TRN-05 | A trainer never goes back to being a plain member. Only erasing the account ends it. | Implemented | ADR 0126 | — |

## Access and contact details

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| TRN-06 | A visitor with no session is refused `401`; an administrator is refused `403`. | Implemented | ADR 0126, ADR 0051 | `MemberTest.AnAnonymousCaller_CannotBecomeATrainer`, `MemberTest.AnAdministrator_CannotBecomeATrainer` |
| TRN-07 | Becoming a trainer does not require a proven address; creating a training does (VER-09). | Implemented | ADR 0090, ADR 0126 | `EmailVerificationTest.TransferringToAnUnverifiedRecipient_IsRefusedByTheDomain` |
| TRN-08 | The browser's form starts from the account: its name, and its own address as the contact address. The trainer may change both later on the profile. | Implemented | ADR 0126 | `BecomeTrainerTests.Submitting_TheAccountsOwnNameAndAddress_MakesATrainerAndOpensTheProfile` |
| TRN-09 | The contact address is never verified, and may differ from the account's address. Notices about a trainer's standing go to the account's address, not the contact address. | Implemented | ADR 0090, ADR 0056 | — |
