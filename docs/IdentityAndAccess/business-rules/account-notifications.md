# Notices to accounts — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#13-notices-to-accounts)

## Notice matrix

| Notice | Sent when | To | Language | Subject (English) |
|---|---|---|---|---|
| Verification link | registration, and each resend while unverified | the account's address | the account's | "Verify your TrainingHub email address" |
| Password reset link | each forgotten-password request for a known address | the account's address | the account's | "Reset your TrainingHub password" |
| Password changed | each successful reset or change | the account's address | the account's | "Your TrainingHub password was changed" |
| Account erased | each erasure | the erased address, carried on the fact | the account's, read before deletion | "Your TrainingHub account was erased" |
| Welcome | becoming a trainer | the trainer's contact address | the account's (LNG-08) | "Welcome aboard!" |
| Contact address changed (the Catalog's) | a trainer changes their contact address | the previous contact address | — | "Your contact email address was changed" |

The language of "Contact address changed" is not checked here; the Catalog's handler reads it.

## Triggers and recipients

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| NTC-01 | The verification link is mailed after registration and after each resend. Nothing is mailed to an account that is gone or already verified. The email says only the newest link works. | Implemented | ADR 0090, ADR 0091 | `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `SendVerificationLinkWhenEmailVerificationRequestedIntegrationEventHandlerTests.Handle_AnAccountThatIsGoneOrAlreadyVerified_SendsNothing`, `SendVerificationLinkWhenEmailVerificationRequestedIntegrationEventHandlerTests.Handle_AMintedInvitation_MailsTheComposersWordsToTheAccountsAddress` |
| NTC-02 | The reset link email states its 15 minutes and its single use. | Implemented | ADR 0084 | `PasswordRecoveryTest.ForgettingAPassword_DeliversALinkThatChangesIt_ThroughRealSmtp`, `NotificationComposerTests.PasswordResetLink_TheAnnouncedWindow_IsTheOneTheStoreStamped` |
| NTC-03 | Every successful reset or change of password is announced to the account's own address. An owner who did not ask is told to ask for a reset at once, which kills every earlier link. | Implemented | ADR 0084, ADR 0159 | `PasswordRecoveryTest.ForgettingAPassword_DeliversALinkThatChangesIt_ThroughRealSmtp`, `SendPasswordChangedNoticeWhenPasswordChangedIntegrationEventHandlerTests.Handle_TellsTheAccountsOwnAddress_InTheLanguageItRead`, `PasswordChangeTest.AChangedPassword_SignsInAlone_AndRingsTheAlarm` |
| NTC-04 | Every erasure is announced to the erased address. The email confirms the erasure to an owner who asked for it, alerts one who did not, and says that registering anew is open to them. | Implemented | ADR 0085 | `AccountErasureTest.TheFarewell_ArrivesAtTheAccountsAddress`, `SendErasureNoticeWhenAccountErasedIntegrationEventHandlerTests.Handle_TellsTheErasedAddress_InTheLanguageTheAccountRead` |
| NTC-05 | Becoming a trainer sends the welcome to the contact address. Registering sends no welcome, and neither does the seeded administrator. | Implemented | ADR 0002, ADR 0090, ADR 0126 | `EmailTest.RegisteringATrainer_DeliversTheWelcomeEmail_ThroughRealSmtp` |

## Silent actions and delivery guarantees

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| NTC-06 | Signing in, being locked out, choosing a language and proving one's address send no email. | Observed | — | — |
| NTC-07 | Every notice is sent after the change commits, from the outbox, at least once. A duplicate email is possible; a notice for a change that rolled back is not. | Implemented | ADR 0002, ADR 0034 | — |
