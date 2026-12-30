# Anti-abuse — Identity & Access rules

[Rule index](../05-business-rules.md) · [Statuses and evidence](../../functional/identity-and-access-rules.md) · [Original section](../../functional/identity-and-access-rules.md#11-anti-abuse)

## Request limits and lockout

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ABU-01 | Failed sign-in, the forgotten-password request, the reset and the verification answer the same way whether or not an account exists. Registration does not (ACC-10). | Implemented | ADR 0084, ADR 0090 | `AuthTest.Login_UnknownUsername_AnswersExactlyLikeAWrongPassword`, `PasswordRecoveryTest.AWrongTokenAndAnUnknownAddress_AnswerTheVerySameRefusal`, `PasswordRecoveryTest.AnAddressNobodyRegistered_IsAnsweredTheSame_AndNothingEverLeaves` |
| ABU-02 | At the BFF, one visitor address may make 10 recovery requests per 15 minutes, counted together across the forgotten-password request and the reset. The eleventh answers a bare `429`, with no queue and no `Retry-After`. | Implemented | ADR 0084 | `BffTests.A_visitors_eleventh_recovery_request_in_a_quarter_hour_is_refused_at_this_door`, `BffTests.An_account_door_is_never_forwarded` |
| ABU-03 | One account may ask for the verification email 5 times per 15 minutes (VER-07). | Implemented | ADR 0090 | `EmailVerificationTest.TheSixthResendInAWindow_IsRefused` |
| ABU-04 | Five failed sign-ins lock an account for five minutes (AUTH-03). | Implemented | — | — |
| ABU-05 | At the BFF, one visitor address may make 10 requests per 15 minutes, counted together across sign-in, registration and the verification link. The eleventh answers a bare `429` and never reaches the API. No window holds at the API, where every browser arrives with the BFF's one address. Anybody who knows a username can still lock its account for five minutes, again and again; that residual is accepted. | Implemented | ADR 0084, ADR 0156 | `BffTests.A_visitors_eleventh_sign_in_is_refused_at_this_door`, `BffTests.A_verification_link_is_counted_in_the_same_window_as_sign_in`, `BffTests.An_account_door_is_never_forwarded` |

## Challenges and secrets

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ABU-06 | The anti-robot challenge (Cloudflare Turnstile) guards the contact form alone, and only when both `Turnstile:SiteKey` and `Turnstile:SecretKey` are configured; with only one of the two, the BFF refuses to start. It is not asked at registration, sign-in or recovery. | Implemented | ADR 0083 | `BffTests.Half_a_key_pair_refuses_to_start`, `BffTests.A_contact_message_with_no_token_is_refused_without_asking_cloudflare` |
| ABU-07 | No secret is kept readable. Passwords are hashed by Identity, the reset and verification credentials are stored only as digests, and no outbox record ever carries a credential, because links are minted at delivery. | Implemented | ADR 0084, ADR 0090 | `PasswordRecoveryRules.TheResetCredential_IsStoredOnlyDigested`, `EmailVerificationRules.TheMapping_KeysTheAccountAndUniquelyIndexesTheDigest` |
