# Password recovery and change — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#5-password-recovery-and-change)

## Requesting a reset

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| PWD-01 | `POST /Auth/forgot-password` (anonymous) answers `202` with no body for any address, known or not, and `400` only when no address is sent. The request only records the address; the lookup, the link and the email come later, from the delivery worker, so neither the status nor the timing reveals who has an account. An unknown address gets no email and leaves no log line. | Implemented | ADR 0084 | `PasswordRecoveryTest.AnAddressNobodyRegistered_IsAnsweredTheSame_AndNothingEverLeaves`, `SendPasswordResetLinkWhenPasswordResetRequestedIntegrationEventHandlerTests.Handle_AnAddressNoAccountListensAt_SendsNothing` |
| PWD-02 | The reset credential is 256 random bits, stored only as its SHA-256 digest, one per account. It lives 15 minutes (a constant, not configuration) and works once. | Implemented | ADR 0084 | `PasswordRecoveryRules.TheResetCredential_DiesInFifteenMinutes`, `PasswordRecoveryRules.OneResetCredential_PerAccount`, `PasswordRecoveryTest.TheRowBehindTheLink_HoldsADigestAndNeverTheToken` |
| PWD-03 | The link goes to the address the account holds (not the one typed), in the account's language. It is `{PublicSite:BaseAddress}/reset-password?token=…`: the token only, no address and no identifier. The email says the link works for 15 minutes, once, and that asking again replaces it. | Implemented | ADR 0084, ADR 0091, ADR 0137 | `SendPasswordResetLinkWhenPasswordResetRequestedIntegrationEventHandlerTests.Handle_AKnownAddress_MailsTheComposersWordsToTheAccountsOwnAddress`, `NotificationComposerTests.PasswordResetLink_TheAnnouncedWindow_IsTheOneTheStoreStamped` |
| PWD-04 | Only the newest reset link works: asking again kills every earlier one. | Implemented | ADR 0084 | `PasswordRecoveryTest.AskingAgain_KillsTheEarlierLink_AndOnlyTheNewestWorks` |

## Redeeming the reset link

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| PWD-05 | `POST /Auth/reset-password` (anonymous) takes the address, the token, the new password and its confirmation. A confirmation that differs answers `400` on `ConfirmPassword`. Every dead link (unknown address, wrong token, expired, used, replaced, lost race) answers the same `400` on `Token`, byte for byte: "This password reset link is invalid or has expired. Request a new one and use the most recent email." | Implemented | ADR 0084 | `PasswordRecoveryTest.AWrongTokenAndAnUnknownAddress_AnswerTheVerySameRefusal`, `PasswordRecoveryTest.ALinkPastItsLifetime_IsRefused` |
| PWD-06 | When the link is good but the new password breaks the policy (ACC-07, ACC-08), the answer is `400` on `Password`, in Identity's own words, and the link stays alive for another try. | Implemented | ADR 0084 | `PasswordRecoveryTest.APasswordThePolicyRefuses_LeavesTheLinkAlive` |
| PWD-07 | A successful reset answers `204`. The old password stops working and the link is spent. Any lockout is lifted and the failure count reset. The "password changed" notice is committed with the change, in the same transaction. | Implemented | ADR 0084 | `PasswordRecoveryTest.ForgettingAPassword_DeliversALinkThatChangesIt_ThroughRealSmtp`, `PasswordResetTokenStoreTests.TryRedeemAsync_TheCurrentCredential_ConsumesItExactlyOnce` |
| PWD-08 | A reset does not sign anybody out: tokens already issued stay valid until they expire (AUTH-10). | Implemented | ADR 0084 | — |
| PWD-09 | A link is never burned by a failure. If Identity refuses the change after the link was consumed, everything rolls back and the link still works. | Implemented | ADR 0084 | — |

## Changing a password while signed in

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| PWD-10 | Any signed-in account, a member or an administrator, changes its password while signed in with `POST /Auth/change-password`: the current password, the new one and its confirmation. A suspended trainer may too. A confirmation that differs answers `400` on `ConfirmNewPassword`. | Implemented | ADR 0159, ADR 0160 | `PasswordChangeTest.ANewPasswordThePolicyRefuses_OrMistyped_ChangesNothing`, `PasswordChangeTest.AnAnonymousCaller_IsRefused`, `PasswordChangeTest.AnAdministrator_ChangesTheirOwnPassword` |
| PWD-11 | The current password is asked as sign-in asks it: a wrong one answers `400` on `CurrentPassword` and counts toward the lockout (AUTH-03), and a locked-out account is refused even the right one. | Implemented | ADR 0156, ADR 0159 | `PasswordChangeTest.AWrongCurrentPassword_ChangesNothing`, `PasswordChangeTest.WrongCurrentPasswords_LockTheAccountAsSignInDoes`, `TransactionRules.TheChangeOfAPassword_DemandsTheCurrentOne_AndRingsTheAlarm` |
| PWD-12 | A new password the policy refuses (ACC-07) answers `400` on `NewPassword`, in the caller's language, and changes nothing. A change that goes through answers `204`; the old password stops working, the change and the password-changed notice commit together (NTC-03), and tokens already issued stay valid until they expire. | Implemented | ADR 0159 | `PasswordChangeTest.AChangedPassword_SignsInAlone_AndRingsTheAlarm` |
| PWD-13 | The change has a page of its own, at `/password`. A member reaches it from their account page, an administrator from the administration's menu, and each is led back where they came from. | Implemented | ADR 0159, ADR 0160 | `AccountTests.EveryAccount_OffersToChangeItsPassword`, `MainLayoutTests.TheOpenMenu_OffersAnAdministratorTheAdministrationDoorsToo`, `ChangePasswordTests.AChange_ReachesTheApi_AndLeadsBackToTheAccount`, `ChangePasswordTests.AnAdministratorsChange_LeadsBackToTheAdministration`, `ChangePasswordTests.ARefusal_ShowsTheApisOwnSentence` |
