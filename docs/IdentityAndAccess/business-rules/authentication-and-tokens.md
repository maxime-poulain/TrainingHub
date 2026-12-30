# Signing in and the token — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#2-signing-in-and-the-token)

## Sign-in and lockout

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AUTH-01 | One signs in with a **username** and a password (`POST /Auth/login`, anonymous): `200` with a token. An email address is not accepted in place of the username. | Implemented | — | `AuthTest.Login_ValidCredentials_ReturnsToken` |
| AUTH-02 | Every failed sign-in answers the same `401` problem document, "Invalid username or password.", with no `domainErrors`: an unknown username, a wrong password and a locked-out account produce the same HTTP response. Timing can differ because an unknown username skips password verification. | Implemented | ADR 0004 | `AuthTest.Login_InvalidPassword_Returns401`, `AuthTest.Login_UnknownUsername_AnswersExactlyLikeAWrongPassword` |
| AUTH-03 | Five failed sign-ins in a row lock the account for five minutes. While locked, even the right password is refused, with the same `401`. A successful sign-in resets the count. Every account is subject to it, the administrator included, and wrong passwords given to the erasure count too (ERA-10). | Implemented | ADR 0156 | `AccountErasureTest.WrongPasswordsAtTheErasure_LockTheAccountAsSignInDoes` |
| AUTH-04 | An unverified account signs in. Identity is never configured to demand a confirmed address or account, and a rule pins that absence. | Implemented | ADR 0090 | `EmailVerificationRules.TheIdentityOptions_NeverDemandAConfirmedEmailToSignIn`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp` |
| AUTH-05 | A suspended trainer signs in like anybody: sign-in does not look at the standing. | Implemented | ADR 0053 | — |

## Token contents and lifetime

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AUTH-06 | The token is a JWT signed with HMAC-SHA256 and the `Jwt:Key` secret; a host without that key refuses to start. Its issuer and audience come from `Jwt:Issuer` and `Jwt:Audience`, and its lifetime from `Jwt:ExpireMinutes`: 60 in the committed Development configuration and in the compose file. The API checks issuer, audience, lifetime and signature on every request, with the framework's default clock tolerance of five minutes. | Implemented | ADR 0009, ADR 0084 | `BffTests.Login_writes_a_session_cookie_that_carries_the_tokens_own_expiry` |
| AUTH-07 | The token carries the username, the account's identifier, the account's email, one role claim per role held, and a first and last name. For a trainer the name is their public one; otherwise it is the account's, and it is absent when there is none. For a trainer alone it also carries `trainer_id`. It never carries the standing, the verification or the language. | Implemented | ADR 0051, ADR 0126 | `TokenServiceTests.ATrainersAccount_CarriesTheThreeTrainerClaims`, `TokenServiceTests.AMembersAccount_IsGreetedByTheNameItRegisteredWith_AndNamesNoTrainer`, `TokenServiceTests.AnAccountWithNoTrainer_ReceivesATokenThatNamesNone` |
| AUTH-08 | What the token says is fixed when it is issued; the standing and the verification are not in it. They are read from the store on every request that depends on them, so a suspension, a reinstatement or a verification takes effect on the next request without signing in again. A trainer's renamed public name reaches the token only at the next sign-in. | Implemented | ADR 0053, ADR 0090 | `SuspendedTrainerTest.AReinstatedTrainer_WritesAgainWithoutSigningInAgain`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp` |
| AUTH-09 | There is no refresh token. A token is issued only at sign-in and when a member becomes a trainer, each time with the full lifetime. | Implemented | ADR 0009, ADR 0126 | `BffTests.The_cookie_session_is_never_extended_past_the_token`, `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |
| AUTH-10 | An issued token is never revoked. After a password reset or an erasure it stays valid until it expires (at most 60 minutes in the committed configuration). After an erasure it reaches nothing: `401` on one's own account (ACC-16), `403` or `404` elsewhere. This residual was accepted, with the short lifetime as the compensating control. | Implemented | ADR 0084, ADR 0085 | `AccountErasureTest.ErasingTheAccount_RemovesTheAccount_ImmediatelyAndForGood` |
| AUTH-11 | Every API log line names its caller by username, `Anonymous` when nobody is signed in, and `System` outside a request. | Implemented | ADR 0027 | `UserIdentityEnricherTests.ASignedCaller_IsNamedByTheUsername` |
