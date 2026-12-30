# Registration and the account — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#1-registration-and-the-account)

## Creating the account

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ACC-01 | Registering (`POST /Auth/register`, anonymous) opens a **member's** account and nothing else: no trainer. It answers `201` with the account's identifier and `Location: /Auth/me`. | Implemented | ADR 0126 | `AuthTest.Register_ValidData_Returns201WithTheAddressOfTheAccount`, `AuthTest.Register_CreatesNoTrainer`, `MemberTest.Register_AsAMember_AnswersTheAccount_AndReadsItBack` |
| ACC-02 | Registration is atomic. The Identity account, its language, its name and the invitation to prove the address commit together in one transaction, across the Identity store and the outbox. A registration that fails leaves no account and mails nobody. | Implemented | ADR 0040, ADR 0126, ADR 0090 | `TransactionRules.Registration_RunsInOneAmbientTransaction` |
| ACC-03 | A registration carries a username, an email, a password, its confirmation, a first name and a last name, all required. The first and last name are 2 to 50 characters each, stored trimmed. A confirmation that differs is refused `400` on `ConfirmPassword` ("The password and confirmation password do not match.") before anything is created. | Implemented | ADR 0126, ADR 0043 | `AuthTest.Register_PasswordMismatch_Returns400`, `AuthTest.Register_TooShortAFirstname_Returns400` |
| ACC-04 | The 2-to-50 bound on the name is checked on the value as sent, and the value is trimmed afterward. A name padded with spaces can therefore be stored shorter than 2 characters (" A " is stored "A"). | Observed | — | — |

## Credentials and uniqueness

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ACC-05 | A username is unique, compared without regard to case. It may hold letters a-z and A-Z, digits and `-._@+`, which are Identity's defaults: nothing narrows them. | Observed | — | `AuthTest.Register_DuplicateUsername_Returns409` |
| ACC-06 | An email address belongs to one account at most (compared without regard to case). Its format is judged only by Identity's own minimal check (one `@`, neither first nor last), which is weaker than the rule a trainer's contact address must meet (TRN-02). | Implemented | — | `AuthTest.Register_DuplicateEmail_Returns409` |
| ACC-07 | A password is at least 12 characters long. It needs no digit, no letter of either case and no symbol: length is what makes it hard to guess. | Implemented | ADR 0079, ADR 0156 | `PasswordPolicyTests.ThePolicy_AsksForTwelveCharacters_AndNoComposition`, `PasswordRecoveryTest.APasswordThePolicyRefuses_LeavesTheLinkAlive`, `DevelopmentDataRules.TheSeededPassword_SatisfiesTheProductionPolicy` |
| ACC-08 | No composition rule applies: "aaaaaaaaaaaa" and "123456789012" are accepted, and Identity's default demand for a lowercase letter is turned off on purpose. | Implemented | ADR 0156 | `PasswordPolicyTests.ThePolicy_AsksForTwelveCharacters_AndNoComposition` |
| ACC-09 | A taken username or email answers `409`; any other refusal from Identity answers `400`. Both are problem documents keyed by field (`Username`, `Email`, `Password`, or the empty key). A request that is both a duplicate and otherwise invalid answers `409`, with every refusal listed. | Implemented | ADR 0004, ADR 0012 | `AuthTest.Register_DuplicateEmail_Returns409`, `AuthTest.Register_DuplicateUsername_Returns409` |
| ACC-10 | Registration says whether a username or an address is already taken, because a person registering needs to know. The account-enumeration oracle this opens is accepted on purpose, bounded by the BFF's window on the account doors (ABU-05). | Implemented | ADR 0156 | `AuthTest.Register_DuplicateEmail_Returns409` |

## Language, names and account details

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ACC-11 | The account's language is recorded at registration, from the culture resolved for that request (LNG-02). | Implemented | ADR 0091, ADR 0088 | `EmailVerificationTest.AFrenchRegistration_IsInvitedInFrench`, `BffTests.The_bffs_own_call_to_the_api_speaks_the_resolved_language` |
| ACC-12 | Registering does not sign anybody in. The browser sends the new member to the sign-in page, and the BFF answers `201` without the API's `Location`. | Implemented | ADR 0126 | `RegisterTests.Register_Accepted_SendsTheVisitorToSignIn`, `BffTests.Registration_is_open_to_a_visitor_who_has_never_signed_in` |
| ACC-13 | The first and last name belong to the account (`AccountName`), one row per account, deleted with it. They are written only at registration, and nothing renames them. A trainer's public name is a separate value the trainer edits; the account keeps its own. | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `TokenServiceTests.AMembersAccount_IsGreetedByTheNameItRegisteredWith_AndNamesNoTrainer` |
| ACC-14 | Accounts that existed before names moved to the account got their trainer's name copied once, by the migration that created the table. | Implemented | ADR 0126 | — |
| ACC-15 | `GET /Auth/me` (any member) answers the caller's own account: identifier, username, email, whether the address is proven, first and last name (null when none was recorded), and whether it is a trainer's (read from the token's `trainer_id` claim). `200`, or `401`. | Implemented | ADR 0126 | `MemberTest.Register_AsAMember_AnswersTheAccount_AndReadsItBack`, `MemberTest.ATrainersAccount_SaysItIsATrainers` |
| ACC-16 | A token that outlived its account (the account was erased) is answered `401` by every action on one's own account: `GET /Auth/me`, language, resend, become-trainer and erase. | Implemented | ADR 0085 | — |
