# Identity & Access — business rules

This page holds the rules of accounts and access, rule by rule, and says for each one whether
master does it and what proves it. Identity & Access is bought rather than modeled: ASP.NET Core
Identity (`IdentityUser<Guid>`, `IdentityRole<Guid>`) in `TrainingHub.Shared.Infrastructure`, its
own `TrainingIdentityDbContext`, four tables this repository adds beside Identity's, and one set of
endpoints, `AuthControllerBase` in `TrainingHub.Shared.Api`, that both hosts publish identically
([Bounded contexts](../strategic-design/bounded-contexts.md#context--identity--access)). The
records under [`docs/adr/`](../adr/README.md) say how it is built; this page says what it does.

A rule keeps its identifier for life, so a rule met in a pull request, a test or a conversation can
always be found here. A rule the business abandons keeps its row, struck through.

**Statuses.** Each says what master does, not what was hoped:

- **Implemented**: the code does it, and a use case reaches it.
- **Domain only**: the aggregate does it, but no use case or endpoint triggers it yet.
- **Decided**: the business agreed on it; nothing builds it yet.
- **Observed**: what the code does, with no business decision behind it.
- **Known gap**: the product differs from a decided rule, on purpose, for now.
- **Open (OPEN-nn)**: it waits for a decision, listed under [Open questions](#open-questions).
- **Withdrawn**: abandoned by a decision; the row says what replaced it.

**Evidence.** *Source* names the records (`ADR 0127`) and the pull requests (`#179`) that decided or
built a rule. *Tests* names the tests that prove it, as `ClassName.MethodName`; a test of the
TestKit runs against both hosts. Two architecture rules hold this page to the code: every cited test
exists, and every cited record exists ([ADR 0134](../adr/0134-hold-the-functional-rules-to-the-code.md)).
Whether a status is true, and whether a test proves what its row says, is a reviewer's call: a
change that alters a business rule changes its row in the same commit.


## Overview

Identity & Access answers one question: who is making this request. Everything else is decided by the context that owns it. The Catalog decides a trainer's standing; Scheduling decides who may take a seat.

An account is a member first ([ADR 0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md)). It becomes a trainer only by choice, and once. An administrator is an account and not a trainer ([ADR 0051](../adr/0051-give-the-administrator-authority-not-a-context.md)).

Who acts:

- **Visitor.** Anybody, signed in or not. A visitor:
  - registers, signs in, asks for a password reset link and redeems it, and redeems an email verification link;
  - chooses the language of the pages (a cookie);
  - reads the public catalog and the sessions a training offers.
- **Member.** Any signed-in account except an administrator's, whether or not it is a trainer. A member:
  - reads their own account (`GET /Auth/me`);
  - chooses the language their account is written to in;
  - asks for the verification email again;
  - becomes a trainer, once;
  - erases their account.
  
  A member whose address is proven may also enroll in another trainer's published session (Scheduling, ENR rules).
- **Trainer.** A member who chose to offer trainings (`POST /Auth/become-trainer`). Their token carries `trainer_id`, which opens the trainer surface: profile, trainings, sessions, attendance.
  - Creating a training also needs a proven address.
  - Every write of the trainer surface needs a trainer who is not suspended.
  - A trainer is still a member.
- **Suspended trainer.** Signs in and keeps every read. Loses every write of the trainer surface, and keeps four writes on their own account, erasing it, asking for the verification email, choosing the language and changing the password, as well as the member surface (SUS-05) ([ADR 0053](../adr/0053-a-suspended-trainer-reads-and-does-not-write.md), [ADR 0085](../adr/0085-let-the-account-erase-itself-trainings-and-all.md), [ADR 0090](../adr/0090-prove-the-address-before-the-catalog-grows.md), [ADR 0091](../adr/0091-write-to-everyone-in-the-language-they-read.md)).
- **Administrator.** An account holding the `Administrator` role and nobody's trainer.
  - Reaches the thirty-six actions under `/Administration` and can change their own password via `POST /Auth/change-password` (POL-12, PWD-10) and choose the language their account is written to in via `PUT /Auth/language` (POL-12, LNG-06).
  - Is refused the trainer surface and the rest of the member surface.
  - Never edits a session beyond a decision on one occurrence (ADM-06), and deletes nobody.
- **The system.**
  - The delivery ledger identifies each consumer below by its stable `ConsumerName` (ADR 0087).
  - The outbox consumers that mint and mail the links and notices: `SendVerificationLink`, `SendPasswordResetLink`, `SendPasswordChangedNotice`, `SendErasureNotice`, `SendWelcomeEmail`, `NotifyPreviousAddress`.
  - The consumers that finish an erasure: `RemoveErasedPortrait`, `RemoveDeletedTrainingFromIndex`, `WithdrawSessionsOfDeletedTrainer`, `WithdrawEnrollmentsOfErasedAccount`.
  - In Development only, the seeder that makes the default administrator.

### An account's life

Two independent facts describe a member: whether the address is proven, and whether the account is a trainer. A trainer also has a standing, Active or Suspended. Lockout is a temporary refusal at sign-in, not a state of the account.

| Stage | How the code says it | What moves the account there |
|---|---|---|
| Registered (unverified member) | an `AspNetUsers` row with `EmailConfirmed = 0`; an `AccountName` row and an `AccountLanguage` row; no `Trainer` row; no `trainer_id` claim | `POST /Auth/register`. Signs in at once; can do everything except create or receive a training and enroll. |
| Verified | `EmailConfirmed = 1` | Redeeming the emailed link (`POST /Auth/verify-email`). Never undone: no flow un-verifies. Accounts that existed before ADR 0090 were set verified by the migration that introduced verification. The seeded administrator and the development fixture accounts are born verified. |
| Trainer | a Catalog `Trainer` whose `UserId` is the account; the `trainer_id` claim in every token issued from then on | `POST /Auth/become-trainer`, once. No way back to a plain member. Independent of verification. |
| Suspended trainer | `Trainer.Status = TrainerStatus.Suspended`, with its `SuspensionReason` | An administrator's `POST /Administration/trainers/{id}/suspend`. Lifted by `/reinstate`. Takes effect on the next request, without signing in again. |
| Locked out (temporary) | Identity's `LockoutEnd` in the future | Five failed sign-ins in a row. Lasts five minutes. A successful password reset clears it. |
| Erased | no row: the account, its name, language and credentials are gone, and for a trainer the trainer and their trainings too | `POST /Auth/erase-account` with the current password. Immediate and final. The username and address are free again at once. |
| Administrator | an account in the `Administrator` role, with no `Trainer` | The Development seeder, or a database operation anywhere else. No endpoint grants the role. |

### What accounts do not do (yet)

Each item below was checked in the code.

- No change of email address, username or account name. `AccountName` is written only at registration. The trainer's public name is the trainer's, edited on the profile.
  - [ADR 0090](../adr/0090-prove-the-address-before-the-catalog-grows.md) records that an email-change flow which un-verifies accounts would reopen the verification checks it declined to write.
- No change of address, username or name while signed in. A password can be changed (PWD-10).
- No refresh token and no revocation. A token lives until it expires: 60 minutes in the committed configuration. A new one is issued only at sign-in and when a member becomes a trainer.
- No sign-out from other devices, and no list of active sessions.
- No going back from trainer to member. Erasing the account is the only way out.
- No anti-robot challenge on registration, sign-in or recovery. Turnstile guards only the contact form.
- No blanket API rate limit. Verification resend (VER-07) and trainer contact (Catalog CON-05) have API limits in addition to the BFF windows (ABU-02, ABU-05).
- No administrator account management through the API: no listing of accounts, no granting of the role, no erasing of a trainer, a training or an account.
- No multi-factor authentication and no external sign-in provider.
- No closing of the registration enumeration oracle: it is accepted, bounded by a window (ACC-10).

### Glossary

| Term | Meaning |
|---|---|
| Account | A set of credentials: username, email, password hash, lockout state, roles. `IdentityUser<Guid>`, used unmodified. Named across contexts only by the kernel's `UserId` ([ADR 0112](../adr/0112-keep-the-identifier-of-an-account-in-the-kernel.md)). |
| Username | Unique, case-insensitive. What one signs in with. |
| Account email | Unique, case-insensitive. Where links and account notices go. Not the trainer's contact address. |
| Account name | The holder's first and last name, given at registration: `AccountName`, read as `AccountHolderName` through `IAccountNameStore`. What a roster, an attendance sheet and a member's token call them. |
| Account language | The language the account's notices are written in: `AccountLanguage`, a neutral code `en`, `fr` or `ru` (`SupportedLanguages`). |
| Member | Any account but an administrator's, trainer or not. Guarded by `MemberPolicy`. |
| Trainer | A Catalog `Trainer` attached to an account by `UserId`, one per account. Its token carries `trainer_id` (`TrainerClaims.TrainerId`). |
| Contact address | The address where a trainer receives catalog inquiries (`Trainer.ContactEmail`). TrainingHub does not verify it or show it to visitors (CON-01). |
| Standing | Whether a trainer is `Active` or `Suspended` (`TrainerStatus`). Read on every guarded write through `ITrainerStandingQuery`. |
| Verified | The account proved its email address: `EmailConfirmed`. Read through `IAccountVerificationQuery` at the boundary, and through `ITrainerVerification` and `IParticipantVerification` in the domains. |
| Verification credential | The emailed link proving the address: `EmailVerificationToken`. 256 bits, stored as a SHA-256 digest, one per account, no expiry. |
| Reset credential | The emailed link replacing a forgotten password: `PasswordResetToken`. 256 bits, stored as a digest, one per account, 15 minutes (`PasswordResetToken.Lifetime`), one use. |
| Token | The JWT the API issues: `ITokenService` / `TokenService`. Held by the BFF, never by the browser. |
| Role | A framework role. One exists: `Administrator` (`IdentityRoles.Administrator`). |
| Policy | A named authorization rule an endpoint demands: `Account`, `Member`, `Trainer`, `ActiveTrainer`, `TrainingOwner`, `VerifiedTrainer`, `Administrator`. |
| Lockout | A temporary refusal to sign in after repeated wrong passwords. Identity's own. |
| Browser session | The BFF's `__Host-bff` cookie, which carries the token server-side and dies with it. Not a training session. |
| Current caller | What a use case knows of the requester: `ICurrentUserService` (`UserId`, `IsTrainer`, `TrainerId`). |
| Fact | What account flows publish, all staged in the Catalog's outbox: `EmailVerificationRequestedIntegrationEvent`, `PasswordResetRequestedIntegrationEvent`, `PasswordChangedIntegrationEvent`, `AccountErasedIntegrationEvent`. The Catalog publishes `TrainerCreatedIntegrationEvent` and `TrainerDeletedIntegrationEvent` for the trainer half. |
| Notice | An email composed by `INotificationComposer` in the recipient's language. The account's are `VerificationLink`, `PasswordResetLink`, `PasswordChanged`, `AccountErased` and `Welcome`. `ContactEmailChanged` is the Catalog's. |
| Reset outcome | What redeeming a reset link came to: `PasswordResetOutcome` (`Succeeded`, `LinkRefused`, `PasswordRefused`). |

## Rules

### 1. Registration and the account

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ACC-01 | Registering (`POST /Auth/register`, anonymous) opens a **member's** account and nothing else: no trainer. It answers `201` with the account's identifier and `Location: /Auth/me`. | Implemented | ADR 0126 | `AuthTest.Register_ValidData_Returns201WithTheAddressOfTheAccount`, `AuthTest.Register_CreatesNoTrainer`, `MemberTest.Register_AsAMember_AnswersTheAccount_AndReadsItBack` |
| ACC-02 | Registration is atomic. The Identity account, its language, its name and the invitation to prove the address commit together in one transaction, across the Identity store and the outbox. A registration that fails leaves no account and mails nobody. | Implemented | ADR 0040, ADR 0126, ADR 0090 | `TransactionRules.Registration_RunsInOneAmbientTransaction` |
| ACC-03 | A registration carries a username, an email, a password, its confirmation, a first name and a last name, all required. The first and last name are 2 to 50 characters each, stored trimmed. A confirmation that differs is refused `400` on `ConfirmPassword` ("The password and confirmation password do not match.") before anything is created. | Implemented | ADR 0126, ADR 0043 | `AuthTest.Register_PasswordMismatch_Returns400`, `AuthTest.Register_TooShortAFirstname_Returns400` |
| ACC-04 | The 2-to-50 bound on the name is checked on the value as sent, and the value is trimmed afterward. A name padded with spaces can therefore be stored shorter than 2 characters (" A " is stored "A"). | Observed | — | — |
| ACC-05 | A username is unique, compared without regard to case. It may hold letters a-z and A-Z, digits and `-._@+`, which are Identity's defaults: nothing narrows them. | Observed | — | `AuthTest.Register_DuplicateUsername_Returns409` |
| ACC-06 | An email address belongs to one account at most (compared without regard to case). Its format is judged only by Identity's own minimal check (one `@`, neither first nor last), which is weaker than the rule a trainer's contact address must meet (TRN-02). | Implemented | — | `AuthTest.Register_DuplicateEmail_Returns409` |
| ACC-07 | A password is at least 12 characters long. It needs no digit, no letter of either case and no symbol: length is what makes it hard to guess. | Implemented | ADR 0079, ADR 0156 | `PasswordPolicyTests.ThePolicy_AsksForTwelveCharacters_AndNoComposition`, `PasswordRecoveryTest.APasswordThePolicyRefuses_LeavesTheLinkAlive`, `DevelopmentDataRules.TheSeededPassword_SatisfiesTheProductionPolicy` |
| ACC-08 | No composition rule applies: "aaaaaaaaaaaa" and "123456789012" are accepted, and Identity's default demand for a lowercase letter is turned off on purpose. | Implemented | ADR 0156 | `PasswordPolicyTests.ThePolicy_AsksForTwelveCharacters_AndNoComposition` |
| ACC-09 | A taken username or email answers `409`; any other refusal from Identity answers `400`. Both are problem documents keyed by field (`Username`, `Email`, `Password`, or the empty key). A request that is both a duplicate and otherwise invalid answers `409`, with every refusal listed. | Implemented | ADR 0004, ADR 0012 | `AuthTest.Register_DuplicateEmail_Returns409`, `AuthTest.Register_DuplicateUsername_Returns409` |
| ACC-10 | Registration says whether a username or an address is already taken, because a person registering needs to know. The account-enumeration oracle this opens is accepted on purpose, bounded by the BFF's window on the account doors (ABU-05). | Implemented | ADR 0156 | `AuthTest.Register_DuplicateEmail_Returns409` |
| ACC-11 | The account's language is recorded at registration, from the culture resolved for that request (LNG-02). | Implemented | ADR 0091, ADR 0088 | `EmailVerificationTest.AFrenchRegistration_IsInvitedInFrench`, `BffTests.The_bffs_own_call_to_the_api_speaks_the_resolved_language` |
| ACC-12 | Registering does not sign anybody in. The browser sends the new member to the sign-in page, and the BFF answers `201` without the API's `Location`. | Implemented | ADR 0126 | `RegisterTests.Register_Accepted_SendsTheVisitorToSignIn`, `BffTests.Registration_is_open_to_a_visitor_who_has_never_signed_in` |
| ACC-13 | The first and last name belong to the account (`AccountName`), one row per account, deleted with it. They are written only at registration, and nothing renames them. A trainer's public name is a separate value the trainer edits; the account keeps its own. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `TokenServiceTests.AMembersAccount_IsGreetedByTheNameItRegisteredWith_AndNamesNoTrainer` |
| ACC-14 | Accounts that existed before names moved to the account got their trainer's name copied once, by the migration that created the table. | Implemented | ADR 0126 | — |
| ACC-15 | `GET /Auth/me` (any member) answers the caller's own account: identifier, username, email, whether the address is proven, first and last name (null when none was recorded), and whether it is a trainer's (read from the token's `trainer_id` claim). `200`, or `401`. | Implemented | ADR 0126 | `MemberTest.Register_AsAMember_AnswersTheAccount_AndReadsItBack`, `MemberTest.ATrainersAccount_SaysItIsATrainers` |
| ACC-16 | A token that outlived its account (the account was erased) is answered `401` by every action on one's own account: `GET /Auth/me`, language, resend, become-trainer and erase. | Implemented | ADR 0085 | — |

### 2. Signing in and the token

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AUTH-01 | One signs in with a **username** and a password (`POST /Auth/login`, anonymous): `200` with a token. An email address is not accepted in place of the username. | Implemented | — | `AuthTest.Login_ValidCredentials_ReturnsToken` |
| AUTH-02 | Every failed sign-in answers the same `401` problem document, "Invalid username or password.", with no `domainErrors`: an unknown username, a wrong password and a locked-out account produce the same HTTP response. Timing can differ because an unknown username skips password verification. | Implemented | ADR 0004 | `AuthTest.Login_InvalidPassword_Returns401`, `AuthTest.Login_UnknownUsername_AnswersExactlyLikeAWrongPassword` |
| AUTH-03 | Five failed sign-ins in a row lock the account for five minutes. While locked, even the right password is refused, with the same `401`. A successful sign-in resets the count. Every account is subject to it, the administrator included, and wrong passwords given to the erasure count too (ERA-10). | Implemented | ADR 0156 | `AccountErasureTest.WrongPasswordsAtTheErasure_LockTheAccountAsSignInDoes` |
| AUTH-04 | An unverified account signs in. Identity is never configured to demand a confirmed address or account, and a rule pins that absence. | Implemented | ADR 0090 | `EmailVerificationRules.TheIdentityOptions_NeverDemandAConfirmedEmailToSignIn`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp` |
| AUTH-05 | A suspended trainer signs in like anybody: sign-in does not look at the standing. | Implemented | ADR 0053 | — |
| AUTH-06 | The token is a JWT signed with HMAC-SHA256 and the `Jwt:Key` secret; a host without that key refuses to start. Its issuer and audience come from `Jwt:Issuer` and `Jwt:Audience`, and its lifetime from `Jwt:ExpireMinutes`: 60 in the committed Development configuration and in the compose file. The API checks issuer, audience, lifetime and signature on every request, with the framework's default clock tolerance of five minutes. | Implemented | ADR 0009, ADR 0084 | `BffTests.Login_writes_a_session_cookie_that_carries_the_tokens_own_expiry` |
| AUTH-07 | The token carries the username, the account's identifier, the account's email, one role claim per role held, and a first and last name. For a trainer the name is their public one; otherwise it is the account's, and it is absent when there is none. For a trainer alone it also carries `trainer_id`. It never carries the standing, the verification or the language. | Implemented | ADR 0051, ADR 0126 | `TokenServiceTests.ATrainersAccount_CarriesTheThreeTrainerClaims`, `TokenServiceTests.AMembersAccount_IsGreetedByTheNameItRegisteredWith_AndNamesNoTrainer`, `TokenServiceTests.AnAccountWithNoTrainer_ReceivesATokenThatNamesNone` |
| AUTH-08 | What the token says is fixed when it is issued; the standing and the verification are not in it. They are read from the store on every request that depends on them, so a suspension, a reinstatement or a verification takes effect on the next request without signing in again. A trainer's renamed public name reaches the token only at the next sign-in. | Implemented | ADR 0053, ADR 0090 | `SuspendedTrainerTest.AReinstatedTrainer_WritesAgainWithoutSigningInAgain`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp` |
| AUTH-09 | There is no refresh token. A token is issued only at sign-in and when a member becomes a trainer, each time with the full lifetime. | Implemented | ADR 0009, ADR 0126 | `BffTests.The_cookie_session_is_never_extended_past_the_token`, `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |
| AUTH-10 | An issued token is never revoked. After a password reset or an erasure it stays valid until it expires (at most 60 minutes in the committed configuration). After an erasure it reaches nothing: `401` on one's own account (ACC-16), `403` or `404` elsewhere. This residual was accepted, with the short lifetime as the compensating control. | Implemented | ADR 0084, ADR 0085 | `AccountErasureTest.ErasingTheAccount_RemovesTheAccount_ImmediatelyAndForGood` |
| AUTH-11 | Every API log line names its caller by username, `Anonymous` when nobody is signed in, and `System` outside a request. | Implemented | ADR 0027 | `UserIdentityEnricherTests.ASignedCaller_IsNamedByTheUsername` |

### 3. Becoming a trainer

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| TRN-01 | `POST /Auth/become-trainer` is the one way a trainer comes into being; `POST /Trainer` does not exist. Any member may call it. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `MemberRules.AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser` |
| TRN-02 | HTTP checks each public name for 2 to 50 characters before trimming and returns field errors on a length violation. The domain checks the trimmed names and the trainer's contact address. A trainer starts without a bio. A domain refusal answers `400` with `Trainer.InvalidFirstname`, `Trainer.InvalidLastname` or `Trainer.InvalidEmail`, and the member stays a member. | Implemented | ADR 0126, ADR 0043 | `MemberTest.ARefusedContactAddress_LeavesTheMemberAMember`, `AuthTest.BecomingATrainer_WithoutABio_AnswersANullBio` |
| TRN-03 | Success answers `201` with `Location: /Trainer/me` and a body holding the trainer's identifier and a fresh token that names the trainer. The token is issued as sign-in issues one, with the same lifetime. The token held before still names no trainer. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `AuthTest.BecomingATrainer_PublishesALocationThatServesTheTrainer` |
| TRN-04 | An account becomes a trainer once. A second request answers `409` ("This account already offers trainings."). The store is asked, not the token, and a unique index on the trainer's account settles two requests that race; the loser gets the same `409`. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |
| TRN-05 | A trainer never goes back to being a plain member. Only erasing the account ends it. | Implemented | ADR 0126 | — |
| TRN-06 | A visitor with no session is refused `401`; an administrator is refused `403`. | Implemented | ADR 0126, ADR 0051 | `MemberTest.AnAnonymousCaller_CannotBecomeATrainer`, `MemberTest.AnAdministrator_CannotBecomeATrainer` |
| TRN-07 | Becoming a trainer does not require a proven address; creating a training does (VER-09). | Implemented | ADR 0090, ADR 0126 | `EmailVerificationTest.TransferringToAnUnverifiedRecipient_IsRefusedByTheDomain` |
| TRN-08 | The browser's form starts from the account: its name, and its own address as the contact address. The trainer may change both later on the profile. | Implemented | ADR 0126 | `BecomeTrainerTests.Submitting_TheAccountsOwnNameAndAddress_MakesATrainerAndOpensTheProfile` |
| TRN-09 | The contact address is never verified, and may differ from the account's address. Notices about a trainer's standing go to the account's address, not the contact address. | Implemented | ADR 0090, ADR 0056 | — |

### 4. Email verification

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| VER-01 | An account is verified when Identity's own `EmailConfirmed` flag is set. Verification is never revoked, and no flow changes an account's address. | Implemented | ADR 0090 | `MemberTest.Register_AsAMember_AnswersTheAccount_AndReadsItBack` |
| VER-02 | Registering stages a request to prove the address. The delivery worker then mints the link and mails it to the account's own address, in the account's language. The credential is 256 random bits, stored only as its SHA-256 digest. There is one per account, and it does not expire. | Implemented | ADR 0090, ADR 0091 | `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `EmailVerificationTokenStoreTests.IssueAsync_AnUnverifiedAccount_StoresOnlyTheDigestOfTheLinksToken`, `EmailVerificationRules.TheStore_MintsFromEntropyAndSpendsWithOneGuardedDelete` |
| VER-03 | The link is `{PublicSite:BaseAddress}/verify-email?token=…`. It carries the token and nothing else. | Implemented | ADR 0090, ADR 0137 | `OptionsRules.OnlyThePublicSite_NamesTheOriginOfEmailedLinks` |
| VER-04 | Only the latest link works. Asking again replaces the credential, and every earlier link dies. | Implemented | ADR 0090 | `EmailVerificationTest.AskingAgain_KillsTheEarlierLink`, `EmailVerificationTokenStoreTests.IssueAsync_ASecondRequest_ReplacesTheOnlyRowAndKillsTheEarlierLink` |
| VER-05 | The link is redeemed through `POST /Auth/verify-email`: anonymous, token in the body. `204` means the address is proven and the link is spent. Every dead link (unknown, superseded, already used, account gone, lost race) answers the same `400` on `Token`: "This verification link is invalid or has already been used. If you already verified your address, just sign in." | Implemented | ADR 0090 | `EmailVerificationTest.AFabricatedToken_AnswersTheOneSentenceEveryDeadLinkGets`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `EmailVerificationTokenStoreTests.TryRedeemAsync_TheCurrentCredential_ConsumesItExactlyOnce` |
| VER-06 | A link is never burned by a failure. If proving the address fails after the link was consumed (a concurrency race), everything rolls back and the link still works. | Implemented | ADR 0090, ADR 0084 | — |
| VER-07 | `POST /Auth/resend-verification` (any member) always answers `202` with no body. For an account already verified, nothing is minted and nothing is mailed. One account may ask 5 times per 15 minutes; the sixth request answers a bare `429`. | Implemented | ADR 0090, ADR 0126 | `EmailVerificationTest.TheSixthResendInAWindow_IsRefused`, `EmailVerificationTest.AnAlreadyVerifiedAccountsResend_AnswersTheSame202_AndMailsNothing` |
| VER-08 | An unverified account may sign in, read everything, manage its profile, become a trainer, choose its language, ask for the link again and erase itself. Three things need a proven address: creating a training (VER-09), receiving a transferred training (VER-10) and enrolling in a session (VER-11). | Implemented | ADR 0090, ADR 0127 | `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `EnrollmentTest.AnEnrollment_IsRefused_ForEachReasonTheModelGives` |
| VER-09 | Creating a training needs a proven address. The `VerifiedTrainer` policy refuses it first, with an empty `403`. The domain refuses it again (`Training.TrainerUnverified`) whatever route the request takes. | Implemented | ADR 0090 | `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `EmailVerificationRules.TheVerificationPolicy_GuardsExactlyTheCreateActionOnEachHost`, `PolicyRegistrationTests.TheVerificationPolicy_DemandsATrainerWhoseAddressIsProven` |
| VER-10 | A training cannot be transferred to a trainer whose address is unproven: `400` with `Training.RecipientUnverified`. The giver is not checked, because an unverified account can never already own a training. | Implemented | ADR 0090 | `EmailVerificationTest.TransferringToAnUnverifiedRecipient_IsRefusedByTheDomain` |
| VER-11 | A member whose address is unproven cannot enroll: `400` with `Enrollment.UnverifiedParticipant` ("Prove your email address before enrolling: every notice about the session is sent to it."). | Implemented | ADR 0127, ADR 0090 | `EnrollmentTest.AnEnrollment_IsRefused_ForEachReasonTheModelGives`, `EnrollmentDomainServiceTests.EnrollAsync_AnUnverifiedMember_IsRefused` |
| VER-12 | Every account that existed when verification was introduced was marked verified ("verified or predates verification"). The seeded administrator and the Development fixture accounts are created verified. | Implemented | ADR 0090 | — |
| VER-13 | The browser's verification page redeems nothing until the person presses its button, because mail scanners open every link. On success, a signed-in session refreshes its standing at once. An unverified account sees a banner that offers the resend. | Implemented | ADR 0090, ADR 0057 | `VerifyEmailTests.ThePage_ReachedWithAToken_RedeemsNothingUntilTheButtonIsPressed`, `VerifyEmailTests.TheClick_ALiveLink_ProvesTheAddressAndRefreshesTheStanding`, `VerificationBannerTests.TheBanner_AnUnverifiedAccount_AsksForTheClickAndOffersTheResend` |

### 5. Password recovery and change

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| PWD-01 | `POST /Auth/forgot-password` (anonymous) answers `202` with no body for any address, known or not, and `400` only when no address is sent. The request only records the address; the lookup, the link and the email come later, from the delivery worker, so neither the status nor the timing reveals who has an account. An unknown address gets no email and leaves no log line. | Implemented | ADR 0084 | `PasswordRecoveryTest.AnAddressNobodyRegistered_IsAnsweredTheSame_AndNothingEverLeaves`, `SendPasswordResetLinkWhenPasswordResetRequestedIntegrationEventHandlerTests.Handle_AnAddressNoAccountListensAt_SendsNothing` |
| PWD-02 | The reset credential is 256 random bits, stored only as its SHA-256 digest, one per account. It lives 15 minutes (a constant, not configuration) and works once. | Implemented | ADR 0084 | `PasswordRecoveryRules.TheResetCredential_DiesInFifteenMinutes`, `PasswordRecoveryRules.OneResetCredential_PerAccount`, `PasswordRecoveryTest.TheRowBehindTheLink_HoldsADigestAndNeverTheToken` |
| PWD-03 | The link goes to the address the account holds (not the one typed), in the account's language. It is `{PublicSite:BaseAddress}/reset-password?token=…`: the token only, no address and no identifier. The email says the link works for 15 minutes, once, and that asking again replaces it. | Implemented | ADR 0084, ADR 0091, ADR 0137 | `SendPasswordResetLinkWhenPasswordResetRequestedIntegrationEventHandlerTests.Handle_AKnownAddress_MailsTheComposersWordsToTheAccountsOwnAddress`, `NotificationComposerTests.PasswordResetLink_TheAnnouncedWindow_IsTheOneTheStoreStamped` |
| PWD-04 | Only the newest reset link works: asking again kills every earlier one. | Implemented | ADR 0084 | `PasswordRecoveryTest.AskingAgain_KillsTheEarlierLink_AndOnlyTheNewestWorks` |
| PWD-05 | `POST /Auth/reset-password` (anonymous) takes the address, the token, the new password and its confirmation. A confirmation that differs answers `400` on `ConfirmPassword`. Every dead link (unknown address, wrong token, expired, used, replaced, lost race) answers the same `400` on `Token`, byte for byte: "This password reset link is invalid or has expired. Request a new one and use the most recent email." | Implemented | ADR 0084 | `PasswordRecoveryTest.AWrongTokenAndAnUnknownAddress_AnswerTheVerySameRefusal`, `PasswordRecoveryTest.ALinkPastItsLifetime_IsRefused` |
| PWD-06 | When the link is good but the new password breaks the policy (ACC-07, ACC-08), the answer is `400` on `Password`, in Identity's own words, and the link stays alive for another try. | Implemented | ADR 0084 | `PasswordRecoveryTest.APasswordThePolicyRefuses_LeavesTheLinkAlive` |
| PWD-07 | A successful reset answers `204`. The old password stops working and the link is spent. Any lockout is lifted and the failure count reset. The "password changed" notice is committed with the change, in the same transaction. | Implemented | ADR 0084 | `PasswordRecoveryTest.ForgettingAPassword_DeliversALinkThatChangesIt_ThroughRealSmtp`, `PasswordResetTokenStoreTests.TryRedeemAsync_TheCurrentCredential_ConsumesItExactlyOnce` |
| PWD-08 | A reset does not sign anybody out: tokens already issued stay valid until they expire (AUTH-10). | Implemented | ADR 0084 | — |
| PWD-09 | A link is never burned by a failure. If Identity refuses the change after the link was consumed, everything rolls back and the link still works. | Implemented | ADR 0084 | — |
| PWD-10 | Any signed-in account, a member or an administrator, changes its password while signed in with `POST /Auth/change-password`: the current password, the new one and its confirmation. A suspended trainer may too. A confirmation that differs answers `400` on `ConfirmNewPassword`. | Implemented | ADR 0159, ADR 0160 | `PasswordChangeTest.ANewPasswordThePolicyRefuses_OrMistyped_ChangesNothing`, `PasswordChangeTest.AnAnonymousCaller_IsRefused`, `PasswordChangeTest.AnAdministrator_ChangesTheirOwnPassword` |
| PWD-11 | The current password is asked as sign-in asks it: a wrong one answers `400` on `CurrentPassword` and counts toward the lockout (AUTH-03), and a locked-out account is refused even the right one. | Implemented | ADR 0156, ADR 0159 | `PasswordChangeTest.AWrongCurrentPassword_ChangesNothing`, `PasswordChangeTest.WrongCurrentPasswords_LockTheAccountAsSignInDoes`, `TransactionRules.TheChangeOfAPassword_DemandsTheCurrentOne_AndRingsTheAlarm` |
| PWD-12 | A new password the policy refuses (ACC-07) answers `400` on `NewPassword`, in the caller's language, and changes nothing. A change that goes through answers `204`; the old password stops working, the change and the password-changed notice commit together (NTC-03), and tokens already issued stay valid until they expire. | Implemented | ADR 0159 | `PasswordChangeTest.AChangedPassword_SignsInAlone_AndRingsTheAlarm` |
| PWD-13 | The change has a page of its own, at `/password`. A member reaches it from their account page, an administrator from the administration's menu, and each is led back where they came from. | Implemented | ADR 0159, ADR 0160 | `AccountTests.EveryAccount_OffersToChangeItsPassword`, `MainLayoutTests.TheOpenMenu_OffersAnAdministratorTheAdministrationDoorsToo`, `ChangePasswordTests.AChange_ReachesTheApi_AndLeadsBackToTheAccount`, `ChangePasswordTests.AnAdministratorsChange_LeadsBackToTheAdministration`, `ChangePasswordTests.ARefusal_ShowsTheApisOwnSentence` |

### 6. Erasing one's account

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ERA-01 | Any member may erase their own account (`POST /Auth/erase-account`), by giving their current password. The password is checked before anything else. A wrong one answers `400` on `Password` ("The password is incorrect.") and erases nothing. | Implemented | ADR 0085, ADR 0126 | `AccountErasureTest.TheWrongPassword_IsRefusedOnItsField_AndErasesNothing`, `TransactionRules.TheErasure_DemandsTheCallersOwnPassword` |
| ERA-02 | Erasure is immediate and final: no grace period, no soft delete, no way back. It answers `204`, and the account no longer signs in. | Implemented | ADR 0085 | `AccountErasureTest.ErasingTheAccount_RemovesTheAccount_ImmediatelyAndForGood`, `MemberTest.AMember_ErasesTheirAccount` |
| ERA-03 | Erasure is one transaction. It records the erasure (`AccountErasedIntegrationEvent`, carrying the account's identifier, address, username and language, read before anything is deleted). For a trainer it then deletes the trainer and, in the same save, every training they own. Finally it deletes the account, and with it the reset and verification links, the language and the name. Either everything is gone or nothing is. For a member who is nobody's trainer, the erasure record is saved alone. | Implemented | ADR 0085, ADR 0126 | `TransactionRules.TheErasure_RunsInOneAmbientTransaction`, `AccountErasureRules.TheFarewell_CarriesItsAddress`, `MemberTest.AMember_ErasesTheirAccount` |
| ERA-04 | Once an erasure has committed, the Catalog finishes it: the farewell is mailed, the portrait's bytes leave the object store, and the trainings leave the public catalog and the search index. | Implemented | ADR 0085 | `AccountErasureTest.TheFarewell_ArrivesAtTheAccountsAddress`, `AccountErasureTest.TheErasedPortrait_LeavesTheObjectStore`, `AccountErasureTest.AnErasedTrainersCatalog_LeavesPublicView` |
| ERA-05 | Scheduling answers an erasure on its own, after it has committed. An erased trainer's drafts are discarded, and their published sessions that are not over are canceled even when participants hold seats; the participants are told (INT-05). An erased member's seats in published sessions that have not begun are given back, and their enrollments kept as `Withdrawn` (ENR-20); nobody is told of that withdrawal (NOT-16). Seats in sessions already under way stay as history. A make-up still open is closed, and a place not used yet is given back (ENR-84). | Implemented | ADR 0118, ADR 0127, ADR 0136 | `SessionWithdrawalConsumerTests.ADeletedTrainer_HasEverySessionCanceled`, `EnrollmentErasureConsumerTests.AnErasedAccount_GivesBackTheSeatsOfSessionsToCome` |
| ERA-06 | The username and the address are free the moment the erasure answers. Anybody, the former owner included, may register them again, and starts from nothing. | Implemented | ADR 0085 | `AccountErasureTest.AFreedUsernameAndAddress_RegisterAgain` |
| ERA-07 | Some things outlive an erasure: the administration's audit journal of its sanctions; the outbox records, address included, until they are swept 14 days after delivery; log lines naming the username, until the log files age out; and in Scheduling, enrollments and the authors of reschedules and cancellations, which keep the account's `UserId` with no name left to read, and attendance entries and make-ups, which name the `EnrollmentId` and so reach the same `UserId` through the enrollment. The identifier still links records across sessions until cleanup unlinks each enrollment, 31 days after its operational window (RET-04). Administrative attendance lookup excludes erased accounts. Sheet details expire under RET-02 and RET-03. [OPEN-15](participant-retention.md), now settled, set that lifetime. An erased trainer's trainings leave the Catalog, and each leaves its title on the enrollments taken in it, where only their participants read it (ENR-49). | Implemented | ADR 0085, ADR 0033, ADR 0127, ADR 0170, ADR 0184, ADR 0185 | `EnrollmentErasureConsumerTests.AnErasedAccount_GivesBackTheSeatsOfSessionsToCome`, `EnrollmentApplicationServiceTests.MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingLeavesTheCatalog`, `AttendanceSheetRepositoryTests.ASheet_ComesBackWithItsDay_ItsRoster_AndItsMarks`, `AttendanceSheetTests.Retention_RemovesRevisionsAndNotesBeforeMarksAndCorrections`, `EnrollmentUnlinkingTests.UnlinkExpiredParticipant_WhenTheGraceEnds_UnlinksAndKeepsWhatTotalsRead`, `ParticipantRetentionWorkerTests.Unlinking_Waits31DaysAfterTheWindowCloses` |
| ERA-08 | A suspended trainer may still erase their account: the right to leave outlives the sanction. | Implemented | ADR 0085 | `AccountErasureTest.ASuspendedTrainer_MayStillEraseTheirAccount`, `SuspendedTrainerTests.TheProfile_ASuspensionInForce_LeavesTheErasureEnabled` |
| ERA-09 | Whether the trainer half of an erasure runs is read from the store, not from the token. A token that disagrees with the store, such as one issued before the account became a trainer, is answered `401` and erases nothing; the erasure succeeds once the session is opened again. | Implemented | ADR 0156 | `AccountErasureTest.ATokenOlderThanTheTrainer_ErasesNothing_UntilTheSessionIsOpenedAgain` |
| ERA-10 | The erasure asks the password as sign-in does: a wrong one counts toward the lockout (AUTH-03), and a locked-out account is refused even the right one, with the same `400` keyed on `Password`. | Implemented | ADR 0156 | `AccountErasureTest.WrongPasswordsAtTheErasure_LockTheAccountAsSignInDoes`, `TransactionRules.TheErasure_DemandsTheCallersOwnPassword` |
| ERA-11 | The farewell fits what the account was. A trainer's speaks of the profile, the trainings and the portrait, and thanks the reader for having taught; a member's says their seats in sessions to come were given back, and thanks them for having learned. Whether the account was a trainer is read from the store at the erasure and carried on the fact. | Implemented | ADR 0085, ADR 0158 | `AccountErasureTest.AMembersFarewell_SpeaksOfNoTraining`, `NotificationComposerTests.TheFarewell_SpeaksOfTeachingOnlyToATrainer` |

### 7. Roles and authorization policies

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| POL-01 | One role exists: `Administrator`. No endpoint grants a role. Development grants it through a seeder (ADM-02), and every other environment through a database operation. | Implemented | ADR 0051 | `AdministratorSeedExtensionsTests.TheConfiguredAccount_IsGrantedTheRole`, `AuthorizationRules.NoInnerLayer_NamesARole` |
| POL-02 | Seven policies decide who may call what. The five that read the account alone are declared and registered in `TrainingHub.Shared.Api`: `Member`, `Account`, `Trainer`, `VerifiedTrainer`, `Administrator`. `TrainingOwner` and `ActiveTrainer` need the Catalog's rows to answer, and the Catalog registers them. Both hosts register all seven. | Implemented | ADR 0051, ADR 0053, ADR 0090, ADR 0126, ADR 0160, ADR 0109 | `PolicyRegistrationTests.TheFivePolicies_AreAllRegistered` |

Policy table for the document:

| Policy | Demands | Carried by |
|---|---|---|
| `Account` | signed in, whoever the caller is | `POST /Auth/change-password` (ADR 0160) and `PUT /Auth/language` (ADR 0206) |
| `Member` | signed in, and not in the `Administrator` role | `MemberControllerBase` (enrollments), and at each action on one's own account under `/Auth` that `Account` does not open: `me`, `resend-verification`, `erase-account`, `become-trainer` |
| `Trainer` | a `trainer_id` claim | `ApiControllerBase`: the Trainer, Training, TrainingSession and Attendance controllers |
| `ActiveTrainer` | a trainer who is not suspended (other callers pass) | named at every write of the trainer surface, never at a read or an administrative action |
| `TrainingOwner` | the caller owns the training the route names; a training that does not exist passes, so the action answers `404` | five write actions of the Training controller |
| `VerifiedTrainer` | a trainer whose address is proven (other callers pass) | `POST /Training` alone |
| `Administrator` | the `Administrator` role | `AdministrationControllerBase`: thirty-six actions under `/Administration` |

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| POL-03 | A member keeps every action on their own account; an administrator is refused all of them but changing their own password and choosing their language (POL-12). | Implemented | ADR 0126, ADR 0160, ADR 0206 | `MemberRules.AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors`, `MemberTest.AnAdministrator_CannotBecomeATrainer`, `MemberTest.AnAdministrator_IsRefusedTheOtherDoorsOfAMember` |
| POL-04 | The trainer surface is refused (`403`) to anybody without `trainer_id`: a member or an administrator. | Implemented | ADR 0051, ADR 0126 | `PolicyRegistrationTests.TheTrainerPolicy_DemandsTheTrainerClaim`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors`, `AdministratorTest.AnAdministrator_IsRefusedTheTrainerSurface` |
| POL-05 | On owner-only routes, an active trainer who reads or writes another trainer's training receives `404`. A suspended trainer receives `403` on writes even if the ownership check also fails (SUS-02). | Implemented | ADR 0051, ADR 0053, ADR 0152 | `TrainingLifecycleTest.Edit_AsNonOwner_Returns404`, `OwnTrainingsTest.TrainingById_BelongingToAnotherTrainer_IsNotFound`, `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface` |
| POL-06 | A training session has no ownership policy. Somebody else's session answers `404`, never `403` (USR-11). | Implemented | ADR 0122 | `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard` |
| POL-07 | Protected routes return `401` without a body for a missing or invalid token. A policy refusal returns `403` without a body unless ownership is the only failed requirement. In that case the API returns `404` with Problem Details (POL-05). | Implemented | ADR 0011, ADR 0152 | `AdministratorTest.AnAnonymousCaller_IsStillRefusedWithUnauthorized`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `TrainingLifecycleTest.Edit_AsNonOwner_Returns404` |
| POL-08 | Some routes need no token: register, login, forgot-password, reset-password, verify-email, everything under `/Catalog` and everything under `/OfferedSession`. | Implemented | ADR 0062, ADR 0128 | `AnonymousAccessRules.TheProxysAnonymousPaths_AreExactlyTheApisAnonymousControllers` |
| POL-09 | Every controller derives from one of six bases that fix its authority: trainer (`ApiControllerBase`), member (`MemberControllerBase`), administrator (`AdministrationControllerBase`), anybody (`AnonymousControllerBase`, `CatalogControllerBase`), or per action (`AuthControllerBase`). | Implemented | ADR 0062, ADR 0054 | `HttpBoundaryRules.EveryController_DerivesFromOneOfTheSixSharedBases` |
| POL-10 | Authorization is decided at the API and nowhere else: no use case and no domain type names a role. No action sits behind both the trainer and the administrator authority, because such an action would be reachable by nobody. | Implemented | ADR 0051, ADR 0054 | `AuthorizationRules.NoInnerLayer_NamesARole`, `AuthorizationRules.NoAction_IsBehindBothAuthoritiesAtOnce` |
| POL-11 | The browser asks the API's own questions. Its `Member`, `Trainer` and `Account` policies mirror the API's, and every administration page demands the role. | Implemented | ADR 0078, ADR 0126, ADR 0160 | `SessionPoliciesTests.TheMemberPolicy_GrantsEveryAccountButAnAdministrators`, `AuthorizationRules.TheBrowsersTrainerDoors_AskTheApisOwnQuestion`, `SessionPoliciesTests.TheAccountPolicy_GrantsEverySignedInAccount_TheAdministratorsIncluded` |
| POL-12 | The `Account` policy asks only for a signed-in caller. It guards two actions, changing one's own password and choosing the language one's account is written to in, and one page, `/password`: the two doors of an account an administrator shares with the members. The language is chosen from the selector, which is open to anybody (LNG-04). | Implemented | ADR 0160, ADR 0206 | `MemberRules.AnAdministrator_SharesTwoDoorsOfAnAccount_AndNoOther`, `MemberTest.AnAdministrator_IsRefusedTheOtherDoorsOfAMember`, `PolicyRegistrationTests.TheAccountPolicy_DemandsASignedInCallerAlone` |

### 8. Suspension and access

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SUS-01 | A suspended trainer keeps every read of their surface, including their standing and the administrator's reason. | Implemented | ADR 0053, ADR 0057 | `SuspendedTrainerTest.ASuspendedTrainer_KeepsEveryRead`, `SuspendedTrainerTest.ASuspendedTrainer_ReadsTheirStandingAndItsReason`, `AuthorizationRules.NoReadOrAdministrativeAction_IsBehindTheStandingPolicy` |
| SUS-02 | A suspended trainer loses every write of the trainer surface, in the Catalog and in Scheduling (sessions, attendance): an empty `403`. | Implemented | ADR 0053 | `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface`, `AuthorizationRules.EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer` |
| SUS-03 | A suspension takes away none of four writes on one's own account: erasing the account, changing the password, asking for the verification email, and choosing the language. | Implemented | ADR 0085, ADR 0090, ADR 0091, ADR 0159 | `AccountErasureTest.ASuspendedTrainer_MayStillEraseTheirAccount`, `AuthorizationRules.EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer` |
| SUS-04 | The standing is read on every guarded write, so a suspension and a reinstatement both take effect on the very next request, without signing in again. | Implemented | ADR 0053 | `SuspendedTrainerTest.AReinstatedTrainer_WritesAgainWithoutSigningInAgain` |
| SUS-05 | A suspension takes away the trainer surface and nothing a member does. A suspended trainer can still enroll in another trainer's session, withdraw and change their seat. | Implemented | ADR 0157 | `AuthorizationRules.NoMemberAction_IsBehindTheStandingPolicy` |
| SUS-06 | The browser shows the write controls of a suspended trainer disabled, beside a banner giving the reason. This is a courtesy; the API is what refuses. | Implemented | ADR 0057 | `SuspendedTrainerTests.TheProfile_ASuspensionInForce_KeepsItsWriteControlsAndDisablesThem`, `SuspendedTrainerTests.TheBanner_ASuspensionInForce_SaysTheReasonInTheAdministratorsOwnWords` |
| SUS-07 | What a suspension does to a trainer's catalog and sessions is decided by the Catalog and by Scheduling: their trainings leave public view, and their published sessions are canceled (INT rules). | Implemented | ADR 0056, ADR 0118 | `TrainingSessionTest.ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts`, `ModerationTest.ASuspendedTrainer_ComesBackExactlyAsTheyLeft` |

### 9. The administrator

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ADM-01 | An administrator is an account and not a trainer: their token carries the role and no `trainer_id`. | Implemented | ADR 0051 | `AdministratorTest.AnAccountWithNoTrainer_SignsInAndReceivesATokenThatNamesNoTrainer`, `TokenServiceTests.AnAccountWithNoTrainer_IsStillNamedAndStillCarriesItsRoles` |
| ADM-02 | In Development only, a seeder makes the default administrator from `Administrator:Username` and `Administrator:Password`: `admin` / `administrator-dev` in each API host's committed `appsettings.Development.json`. It creates the role and the account if either is missing. The account gets the address `<username>@traininghub.local`, is born verified, and has no name, no language and no trainer. Then the seeder grants the role. An account that already exists keeps its password. A missing password or one Identity refuses is logged, and the host starts anyway. Nothing runs while the OpenAPI document is generated. | Implemented | ADR 0051, ADR 0003, ADR 0035 | `AdministratorSeedExtensionsTests.OutsideDevelopment_ItGrantsNothing`, `AdministratorSeedExtensionsTests.AConfiguredAccountThatDoesNotExist_IsCreatedAndGrantedTheRole`, `AdministratorSeedExtensionsTests.AnAccountThatAlreadyExists_KeepsItsPassword` |
| ADM-03 | Outside Development, the role is granted by hand, in the database. | Implemented | ADR 0051 | — |
| ADM-04 | An administrator may list trainers and trainings with filters; suspend or reinstate a trainer, giving a reason (1 to 500 characters); withhold or release a training, giving a reason; list the outbox messages that stopped; and send one back. With the actions on attendance (ADM-07), on conduct (ENR-44–48) and on one occurrence of a session (ADM-06), and the reads of the practical needs shared for a session (ENR-87) and of the survey averages (ENR-98), and the closing of rooms (SES-30 to SES-33), that makes thirty-six actions under `/Administration`. | Implemented | ADR 0051, ADR 0052, ADR 0054, ADR 0061 | `ModerationTest.ASuspendedTrainer_ComesBackExactlyAsTheyLeft`, `OutboxOperatorSurfaceTest.TheOperatorSurface_IsRefusedToATrainer`, `AdministrationListTest.ATrainer_IsRefusedBothListings` |
| ADM-05 | An administrator may not: use the trainer surface (profile, trainings, sessions, attendance) or the member surface (their own account but its password and its language (POL-12), verification email, becoming a trainer, enrolling), each refused `403`; delete or erase a trainer, a training or an account, since no administrative action deletes anything; or grant a role. An administrator's own account leaves by hand. | Implemented | ADR 0051, ADR 0085, ADR 0126, ADR 0206 | `AdministratorTest.AnAdministrator_IsRefusedTheTrainerSurface`, `MemberTest.AnAdministrator_CannotBecomeATrainer`, `MemberTest.AnAdministrator_IsRefusedTheOtherDoorsOfAMember` |
| ADM-06 | An administrator never edits a session. For one occurrence they may ask for cover, postpone it, hold it elsewhere or cancel it (USR-07, SES-29, CAN-07), and they are alerted when it stays without a date (NOT-38). Closing a room changes no session either (SES-32). Catalog decisions reach Scheduling through integration events. A direct correction loads only the attendance sheet (ADM-07). | Implemented | ADR 0051, ADR 0118 | `AdministratorTest.AnAdministrator_IsRefusedTheTrainerSurface`, `TrainingSessionTest.ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts` |
| ADM-07 | Administrators search by exact first and last name. Only people with recorded marks appear. Email distinguishes namesakes. The administrator selects one person, reviews their recorded marks and corrects one with a confidential reason (ATT-13). Neither the roster nor private observations, grades or reasons are returned. | Implemented | ADR 0146, ADR 0169 | `AttendanceTest.AdministratorCorrectsOnlyRecordedMarksWithAPrivateReason`, `AttendanceAdministrationTests.SearchDisambiguatesByEmailAndDropsStaleMatches` |
| ADM-08 | Signed in without a return address, an administrator lands on the administration. | Implemented | ADR 0078 | `LoginTests.SignIn_AnAdministratorWithNoReturnAddress_GoesToTheAdministration` |
| ADM-09 | Anybody without the role, trainers included, is refused the administrative surface with `403`; a caller with no session is refused with `401`. | Implemented | ADR 0051 | `AdministratorTest.ATrainer_IsRefusedTheAdministrativeSurface`, `AdministratorTest.AnAnonymousCaller_IsRefusedTheAdministrativeSurfaceWithUnauthorized` |

### 10. The browser session (BFF)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| BFF-01 | The browser never holds the token. The BFF signs in by calling the API, keeps the token inside its own session cookie, and answers the browser `204` with that cookie. | Implemented | ADR 0009 | `BffTests.Login_answers_a_cookie_and_never_the_token`, `BffTests.An_account_door_is_never_forwarded` |
| BFF-02 | The session cookie is `__Host-bff`: HttpOnly, sent only over HTTPS, SameSite=Strict. It expires exactly when the token does, nothing extends it, and it is not kept by the browser beyond the session. | Implemented | ADR 0009 | `BffTests.Login_writes_a_session_cookie_that_carries_the_tokens_own_expiry`, `BffTests.The_cookie_session_is_never_extended_past_the_token` |
| BFF-03 | A refused sign-in passes on the API's status (`401`) without its body. | Implemented | ADR 0009 | `BffTests.Login_passes_the_apis_refusal_through` |
| BFF-04 | Everything under `/api` is forwarded to the API with the token attached on the server side and the prefix removed, and needs a session (`401` otherwise). The exceptions are `/api/Catalog/**` and `/api/OfferedSession/**`, forwarded without a session; they still carry the token of a visitor who has one. Under `/api/Auth`, only the actions BFF-05 names are forwarded. | Implemented | ADR 0009, ADR 0062, ADR 0128 | `BffTests.A_forwarded_call_carries_the_token_and_drops_the_prefix`, `BffTests.A_forwarded_call_without_a_session_never_reaches_the_api`, `BffTests.The_catalog_is_forwarded_without_a_session_and_without_a_token` |
| BFF-05 | The conversations that change or start a session are the BFF's own endpoints, not forwarded. Open to a visitor: `/bff/login`, `/bff/register`, `/bff/forgot-password`, `/bff/reset-password`, `/bff/verify-email`, `/bff/user`, `/bff/turnstile`, `/bff/culture`. Requiring a session: `/bff/logout`, `/bff/erase-account`, `/bff/become-trainer`. The proxy forwards four account actions, each for its own method and with a session: reading the account (`/Auth/me`), changing the language, changing the password and resending the verification email. Any other request under `/api/Auth` is never forwarded and answers `404` with a session, `401` without one. A new account action stays closed until it is added to these four. | Implemented | ADR 0009, ADR 0062, ADR 0084, ADR 0085, ADR 0090, ADR 0126, ADR 0159 | `BffTests.Registration_is_open_to_a_visitor_who_has_never_signed_in`, `BffTests.Erasing_without_a_session_is_refused_before_the_api_hears_of_it`, `BffTests.An_account_door_is_never_forwarded`, `BffTests.An_account_door_without_a_session_is_refused`, `BffTests.An_account_action_is_not_forwarded_for_another_method`, `BffTests.An_account_action_of_a_signed_in_member_is_forwarded` |
| BFF-06 | Every `/bff` call, and every write under `/api`, must carry `X-Requested-With: TrainingHub.Blazor`, or it is refused `403` before anything else. A `GET` or `HEAD` under `/api` that the browser marks `Sec-Fetch-Site: same-origin` is admitted without it, so the page's own images load. | Implemented | ADR 0009, ADR 0063 | `BffTests.A_call_that_says_nothing_about_where_it_came_from_is_refused`, `BffTests.An_image_this_application_asked_for_reaches_the_api_without_the_application_header`, `BffTests.A_write_from_this_origin_without_the_application_header_is_still_refused`, `BffTests.A_forwarded_call_without_the_application_header_is_refused_even_with_a_session`, `BffTests.A_contact_message_without_the_application_header_is_refused`, `BffTests.User_without_the_application_header_is_refused` |
| BFF-07 | `/bff/user` is the front end's only source of identity. It answers the session's claims, or an empty list for nobody. | Implemented | ADR 0009 | `BffTests.User_is_anonymous_before_signing_in`, `BffTests.User_reports_the_canonical_name_claim_after_signing_in` |
| BFF-08 | Becoming a trainer moves the browser session onto the token the API answers, so the trainer's doors open without signing in again. A refusal passes through, body and status. | Implemented | ADR 0126 | `BffTests.Becoming_a_trainer_moves_the_session_onto_the_token_the_api_answers`, `BffTests.Becoming_a_trainer_refused_passes_the_apis_problem_through` |
| BFF-09 | Erasing forwards the password with the session's token. On success the BFF ends the session; on refusal it passes the problem through and keeps the session. | Implemented | ADR 0085 | `BffTests.An_erased_account_leaves_no_session_behind`, `BffTests.An_erasure_the_api_refuses_passes_through_and_keeps_the_session`, `BffTests.Erasing_the_account_calls_the_api_as_the_sessions_owner` |
| BFF-10 | Signing out ends the cookie session (`204`); it needs a session and the application header. The token itself is not revoked: it never left the server. | Implemented | ADR 0009 | `BffTests.Logout_ends_the_session_rather_than_forgetting_it`, `BffTests.Logout_without_the_application_header_is_refused` |
| BFF-11 | For registration and reset, the API's problem document passes through, so the form shows per-field messages. A forgotten-password request and a verification redemption answer a bare status. | Implemented | ADR 0084, ADR 0090 | `BffTests.Registration_passes_the_apis_problem_document_through`, `BffTests.A_reset_passes_the_apis_problem_document_through`, `BffTests.A_dead_verification_link_answers_the_bare_status_too` |
| BFF-12 | A refusal by the BFF's own authorization answers `401` or `403`, never a redirect. | Implemented | ADR 0009 | `BffTests.An_authorization_denial_answers_403_rather_than_a_redirect` |
| BFF-13 | After sign-in, a return address that is a local path is honored, and one naming another origin is refused, whatever its spelling. Without one, a trainer lands on their trainings, an administrator on the administration, and anybody else on the catalog. | Implemented | ADR 0074, ADR 0078 | `LoginTests.SignIn_AReturnAddressThatIsAPath_IsHonored`, `LoginTests.SignIn_ATrainerWithNoReturnAddress_GoesToTheirOwnTrainings`, `LoginTests.SignIn_AnAdministratorWithNoReturnAddress_GoesToTheAdministration`, `LoginTests.SignIn_AnAccountThatIsNeither_GoesToTheCatalog`, `LoginTests.SignIn_AReturnAddressNamingAnotherOrigin_IsRefused` |

### 11. Anti-abuse

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ABU-01 | Failed sign-in, the forgotten-password request, the reset and the verification answer the same way whether or not an account exists. Registration does not (ACC-10). | Implemented | ADR 0084, ADR 0090 | `AuthTest.Login_UnknownUsername_AnswersExactlyLikeAWrongPassword`, `PasswordRecoveryTest.AWrongTokenAndAnUnknownAddress_AnswerTheVerySameRefusal`, `PasswordRecoveryTest.AnAddressNobodyRegistered_IsAnsweredTheSame_AndNothingEverLeaves` |
| ABU-02 | At the BFF, one visitor address may make 10 recovery requests per 15 minutes, counted together across the forgotten-password request and the reset. The eleventh answers a bare `429`, with no queue and no `Retry-After`. | Implemented | ADR 0084 | `BffTests.A_visitors_eleventh_recovery_request_in_a_quarter_hour_is_refused_at_this_door`, `BffTests.An_account_door_is_never_forwarded` |
| ABU-03 | One account may ask for the verification email 5 times per 15 minutes (VER-07). | Implemented | ADR 0090 | `EmailVerificationTest.TheSixthResendInAWindow_IsRefused` |
| ABU-04 | Five failed sign-ins lock an account for five minutes (AUTH-03). | Implemented | — | — |
| ABU-05 | At the BFF, one visitor address may make 10 requests per 15 minutes, counted together across sign-in, registration and the verification link. The eleventh answers a bare `429` and never reaches the API. No window holds at the API, where every browser arrives with the BFF's one address. Anybody who knows a username can still lock its account for five minutes, again and again; that residual is accepted. | Implemented | ADR 0084, ADR 0156 | `BffTests.A_visitors_eleventh_sign_in_is_refused_at_this_door`, `BffTests.A_verification_link_is_counted_in_the_same_window_as_sign_in`, `BffTests.An_account_door_is_never_forwarded` |
| ABU-06 | The anti-robot challenge (Cloudflare Turnstile) guards the contact form alone, and only when both `Turnstile:SiteKey` and `Turnstile:SecretKey` are configured; with only one of the two, the BFF refuses to start. It is not asked at registration, sign-in or recovery. | Implemented | ADR 0083 | `BffTests.Half_a_key_pair_refuses_to_start`, `BffTests.A_contact_message_with_no_token_is_refused_without_asking_cloudflare` |
| ABU-07 | No secret is kept readable. Passwords are hashed by Identity, the reset and verification credentials are stored only as digests, and no outbox record ever carries a credential, because links are minted at delivery. | Implemented | ADR 0084, ADR 0090 | `PasswordRecoveryRules.TheResetCredential_IsStoredOnlyDigested`, `EmailVerificationRules.TheMapping_KeysTheAccountAndUniquelyIndexesTheDigest` |

### 12. Languages

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| LNG-01 | The application speaks English (the default), French and Russian. | Implemented | ADR 0088 | `NotificationComposerTests.EveryNotice_TheThreeSupportedLanguages_AnswersWordsOfThatLanguage` |
| LNG-02 | The BFF settles the language once per request: the culture cookie first, then the browser's `Accept-Language`, then English. A regional variant reads as its language (`fr-BE` reads French). The WebAssembly application resolves no language of its own. | Implemented | ADR 0088, ADR 0100 | `BffTests.The_cookie_choice_wins_over_the_browsers_header`, `BffTests.A_language_nobody_offers_falls_back_to_english`, `LocalizationRules.TheWebAssemblyBoot_ResolvesNoCultureOfItsOwn` |
| LNG-03 | The BFF passes the language it settled to the API in `Accept-Language`, on forwarded calls and on its own. The API reads that header and nothing else. | Implemented | ADR 0088 | `BffTests.The_choice_reaches_the_api_as_accept_language`, `LocalizationExtensionsTests.TheRequestLocalization_ReadsTheAcceptLanguageHeader_AndNothingElse`, `LocalizationRules.BothApiHosts_ResolveTheSameCulture` |
| LNG-04 | Choosing a language (`POST /bff/culture`, open to anybody) sets the culture cookie: one year, HttpOnly, HTTPS only, SameSite=Lax. A language the application does not offer answers `400`. | Implemented | ADR 0088 | `BffTests.The_choice_is_a_cookie_a_year_long_and_script_cannot_read_it`, `BffTests.A_language_the_list_does_not_offer_is_refused` |
| LNG-05 | A signed-in visitor who chooses a language, an administrator included, also changes their account's language, which is recorded first. If the API refuses for any reason other than an expired session, the BFF answers `502` and leaves the cookie as it was. A visitor without a session changes the cookie alone. | Implemented | ADR 0091, ADR 0206 | `BffTests.A_signed_in_visitor_records_the_choice_on_their_account_too`, `BffTests.A_choice_the_api_refuses_to_record_leaves_the_cookie_as_it_was`, `BffTests.A_visitor_with_no_session_changes_the_cookie_and_tells_the_api_nothing` |
| LNG-06 | An account holds exactly one language. It is set at registration (ACC-11) and changed with `PUT /Auth/language` (any signed-in account, a suspended trainer and an administrator included): `204`, `400` for a language not offered, `401`. An administrator's account starts without one (ADM-02), and is written to in English until they choose. Choosing again replaces the choice. | Implemented | ADR 0091, ADR 0126, ADR 0206 | `AccountLanguageStoreTests.SetAsync_ChoosingAgain_ReplacesTheChoiceRatherThanAddingToIt`, `MemberTest.AnAdministrator_ChoosesTheLanguageTheyAreWrittenToIn`, `MemberTest.AnAnonymousCaller_CannotChooseAnAccountsLanguage`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors` |
| LNG-07 | Every account notice is written in its recipient's language, read in the same place as their address. An account with no recorded language, or one naming a language the application does not offer, is written to in English. | Implemented | ADR 0091 | `LocalizationRules.EveryNotice_ReadsItsLanguageWhereItReadsItsAddress`, `NotificationComposerTests.VerificationLink_NoLanguageAtAll_FallsBackToTheDefault`, `NotificationComposerTests.VerificationLink_ALanguageThatNamesNothing_FallsBackToTheDefaultInsteadOfThrowing` |
| LNG-08 | The welcome is written in the language the account recorded, like every other notice, not in the language of the request that made the trainer. No application layer reads the culture of the request. | Implemented | ADR 0091, ADR 0158 | `EmailTest.TheWelcome_IsWrittenInTheLanguageTheAccountRecorded`, `AccountWordsRules.NoApplicationLayer_ReadsTheCultureOfTheRequest` |
| LNG-09 | The API's own account sentences (a failed sign-in, both dead links, the password confirmation, the wrong password at the erasure, an account that already offers trainings) and Identity's refusals the product can meet (a taken or malformed username or address, a password too short, a wrong password, the two generic failures) are answered in the caller's language, from `AccountResources`. The codes on the wire do not change. | Implemented | ADR 0089, ADR 0158 | `AuthTest.ARegistrationInFrench_IsRefusedInFrench`, `PasswordRecoveryTest.AMistypedConfirmation_IsRefusedInTheCallersLanguage`, `LocalizedIdentityErrorDescriberTests.EveryRefusal_KeepsIdentitysCode_AndSpeaksTheCallersLanguage`, `AccountWordsRules.EveryAccountSentence_IsReadFromTheAccountFamily` |
| LNG-10 | A business refusal with one fixed sentence is answered in the caller's language, such as a class that can no longer be declined or a photo whose file is damaged. A refusal whose sentence carries a value, or whose code several sentences share, is answered in English when its code has no translation. The code on the wire does not change. | Implemented | ADR 0089 | `ProblemResultExtensionsTests.ARefusalWithItsOwnCode_IsReadInEachLanguage`, `ErrorFormatTest.FrenchRequest_ReadsTheSameCode_WithTheRefusalTranslated`, `LocalizationRules.EveryRefusalWithOneFixedSentence_IsTranslated` |

### 13. Notices to accounts

| Notice | Sent when | To | Language | Subject (English) |
|---|---|---|---|---|
| Verification link | registration, and each resend while unverified | the account's address | the account's | "Verify your TrainingHub email address" |
| Password reset link | each forgotten-password request for a known address | the account's address | the account's | "Reset your TrainingHub password" |
| Password changed | each successful reset or change | the account's address | the account's | "Your TrainingHub password was changed" |
| Account erased | each erasure | the erased address, carried on the fact | the account's, read before deletion | "Your TrainingHub account was erased" |
| Welcome | becoming a trainer | the trainer's contact address | the account's (LNG-08) | "Welcome aboard!" |
| Contact address changed (the Catalog's) | a trainer changes their contact address | the previous contact address | — | "Your contact email address was changed" |

The language of "Contact address changed" is not checked here; the Catalog's handler reads it.


| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| NTC-01 | The verification link is mailed after registration and after each resend. Nothing is mailed to an account that is gone or already verified. The email says only the newest link works. | Implemented | ADR 0090, ADR 0091 | `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp`, `SendVerificationLinkWhenEmailVerificationRequestedIntegrationEventHandlerTests.Handle_AnAccountThatIsGoneOrAlreadyVerified_SendsNothing`, `SendVerificationLinkWhenEmailVerificationRequestedIntegrationEventHandlerTests.Handle_AMintedInvitation_MailsTheComposersWordsToTheAccountsAddress` |
| NTC-02 | The reset link email states its 15 minutes and its single use. | Implemented | ADR 0084 | `PasswordRecoveryTest.ForgettingAPassword_DeliversALinkThatChangesIt_ThroughRealSmtp`, `NotificationComposerTests.PasswordResetLink_TheAnnouncedWindow_IsTheOneTheStoreStamped` |
| NTC-03 | Every successful reset or change of password is announced to the account's own address. An owner who did not ask is told to ask for a reset at once, which kills every earlier link. | Implemented | ADR 0084, ADR 0159 | `PasswordRecoveryTest.ForgettingAPassword_DeliversALinkThatChangesIt_ThroughRealSmtp`, `SendPasswordChangedNoticeWhenPasswordChangedIntegrationEventHandlerTests.Handle_TellsTheAccountsOwnAddress_InTheLanguageItRead`, `PasswordChangeTest.AChangedPassword_SignsInAlone_AndRingsTheAlarm` |
| NTC-04 | Every erasure is announced to the erased address. The email confirms the erasure to an owner who asked for it, alerts one who did not, and says that registering anew is open to them. | Implemented | ADR 0085 | `AccountErasureTest.TheFarewell_ArrivesAtTheAccountsAddress`, `SendErasureNoticeWhenAccountErasedIntegrationEventHandlerTests.Handle_TellsTheErasedAddress_InTheLanguageTheAccountRead` |
| NTC-05 | Becoming a trainer sends the welcome to the contact address. Registering sends no welcome, and neither does the seeded administrator. | Implemented | ADR 0002, ADR 0090, ADR 0126 | `EmailTest.RegisteringATrainer_DeliversTheWelcomeEmail_ThroughRealSmtp` |
| NTC-06 | Signing in, being locked out, choosing a language and proving one's address send no email. | Observed | — | — |
| NTC-07 | Every notice is sent after the change commits, from the outbox, at least once. A duplicate email is possible; a notice for a change that rolled back is not. | Implemented | ADR 0002, ADR 0034 | — |

## Open questions

| ID | Question | What master does meanwhile | Rules |
|---|---|---|---|
| ~~OPEN-26~~ | Should registration stop saying which username or address is taken? | ADR 0156: no; the account doors' window bounds it. | ACC-10 |
| ~~OPEN-27~~ | Should erasure decide the trainer half from the store rather than the token? | ADR 0156: yes; a token that disagrees is answered `401`. | ERA-09 |
| ~~OPEN-28~~ | Should wrong passwords at erasure count toward lockout, or be limited? | ADR 0156: they count toward the sign-in lockout. | ERA-10 |
| ~~OPEN-29~~ | Should a member who never trained receive a farewell that does not speak of trainings and teaching? | ADR 0158: yes, two texts. | ERA-11 |
| ~~OPEN-30~~ | Should a suspended trainer keep enrolling, withdrawing and changing seats as a member? | ADR 0157: yes, on purpose. | SUS-05 |
| ~~OPEN-31~~ | Should sign-in, registration and verification be rate-limited, should the recovery window also hold at the API, and is a repeatable five-minute lockout by a stranger acceptable? | ADR 0156: one BFF window for the three; none at the API; the lockout residual is accepted. | ABU-05, AUTH-03 |
| ~~OPEN-32~~ | Should the welcome use the account's recorded language rather than the request's? | ADR 0158: yes. | LNG-08 |
| ~~OPEN-33~~ | Should an account be able to change its address, username, name or password while signed in? Changing the address would reopen ADR 0090's skipped checks. | ADR 0159: the password, yes; the address, the username and the name wait for a need. | ACC-13, VER-01 |
| ~~OPEN-34~~ | Is the password policy (4 characters, one lowercase letter by framework default) the business's decision, and should the account address meet the trainer's address rule? | ADR 0156: 12 characters, no composition rule. The account address keeps Identity's check (ACC-06). | ACC-06, ACC-07, ACC-08 |
| ~~OPEN-35~~ | Should the API's own account sentences and Identity's refusals be translated? | ADR 0158: yes, from `AccountResources`. | LNG-09 |

## Architectural context

| Decision | Record |
|---|---|
| Identity & Access is bought, not modeled: `IdentityUser<Guid>` and `IdentityRole<Guid>` unmodified, in `TrainingIdentityDbContext`, beside four tables keyed by the account (reset credential, verification credential, language, name) that cascade with it. | ADR 0084, ADR 0090, ADR 0091, ADR 0126 |
| An account is named everywhere by the kernel's `UserId`; a trainer is not an account. | ADR 0112, ADR 0120 |
| Both hosts publish one set of account endpoints from `AuthControllerBase`. Each host supplies only how a trainer is created and erased. | ADR 0126, ADR 0085 |
| Recovery and verification are shared Identity services (`PasswordRecoveryService`, `EmailVerificationService`), not use cases of either stack. | ADR 0084, ADR 0090 |
| Account facts are staged in the Catalog's outbox (`IIntegrationEventPublisher<IUnitOfWork>`), inside the transaction that makes the change. | ADR 0002, ADR 0040, ADR 0132 |
| Another context asks about an account only through ports no context owns: `IAccountVerificationQuery`, `ITrainerIdentityQuery`, `ITrainerAccountQuery`, `IAccountLanguageQuery`, `IAccountNameStore`. | ADR 0116 |
| The access token stays in the BFF; the browser talks only to its own origin. | ADR 0009 |
| Authorization lives at the API; the browser mirrors it as a courtesy. | ADR 0051, ADR 0057, ADR 0078 |
