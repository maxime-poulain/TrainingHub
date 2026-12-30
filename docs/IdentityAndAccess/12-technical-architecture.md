# Identity & Access technical architecture

Both hosts publish the same account endpoints through `AuthControllerBase` in
`TrainingHub.Shared.Api`. The ASP.NET Core Identity implementation lives in
`TrainingHub.Shared.Infrastructure` and uses `TrainingIdentityDbContext`.

Both hosts share the following nine decisions. Each summary retains the wording of
the [original register](../functional/identity-and-access-rules.md#architectural-context).
Follow the linked ADRs for rationale and the [decision index](adr/README.md) for amendments.
See [integration contracts](11-integration-contracts.md) for the effects on other contexts.

## Account storage and identity

| Decision | Record |
|---|---|
| Identity & Access is bought, not modeled: `IdentityUser<Guid>` and `IdentityRole<Guid>` unmodified, in `TrainingIdentityDbContext`, beside four tables keyed by the account (reset credential, verification credential, language, name) that cascade with it. | [ADR 0084](../adr/0084-reset-a-forgotten-password-with-a-credential-the-database-cannot-leak.md), [ADR 0090](../adr/0090-prove-the-address-before-the-catalog-grows.md), [ADR 0091](../adr/0091-write-to-everyone-in-the-language-they-read.md), [ADR 0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md) |
| An account is named everywhere by the kernel's `UserId`; a trainer is not an account. | [ADR 0112](../adr/0112-keep-the-identifier-of-an-account-in-the-kernel.md), [ADR 0120](../adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md) |

## Shared account services

| Decision | Record |
|---|---|
| Both hosts publish one set of account endpoints from `AuthControllerBase`. Each host supplies only how a trainer is created and erased. | [ADR 0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md), [ADR 0085](../adr/0085-let-the-account-erase-itself-trainings-and-all.md) |
| Recovery and verification are shared Identity services (`PasswordRecoveryService`, `EmailVerificationService`), not use cases of either stack. | [ADR 0084](../adr/0084-reset-a-forgotten-password-with-a-credential-the-database-cannot-leak.md), [ADR 0090](../adr/0090-prove-the-address-before-the-catalog-grows.md) |

## Account queries and the outbox

| Decision | Record |
|---|---|
| Account facts are staged in the Catalog's outbox (`IIntegrationEventPublisher<IUnitOfWork>`), inside the transaction that makes the change. | [ADR 0002](../adr/0002-keep-domain-reactions-in-the-transaction-and-deliver-integration-events-through-an-outbox.md), [ADR 0040](../adr/0040-register-the-trainer-and-the-account-in-one-transaction.md), [ADR 0132](../adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md) |
| Another context asks about an account only through ports no context owns: `IAccountVerificationQuery`, `ITrainerIdentityQuery`, `ITrainerAccountQuery`, `IAccountLanguageQuery`, `IAccountNameStore`. | [ADR 0116](../adr/0116-ask-another-context-through-a-port-no-context-owns.md) |

## Browser sessions and API authorization

| Decision | Record |
|---|---|
| The access token stays in the BFF; the browser talks only to its own origin. | [ADR 0009](../adr/0009-hold-the-access-token-in-the-bff-instead-of-the-browser.md) |
| Every page is served without a session, and the application's router asks for the sign-in. | [ADR 0215](../adr/0215-serve-every-page-to-anybody-and-let-the-router-ask-for-the-sign-in.md) |
| Authorization lives at the API; the browser mirrors it as a courtesy. | [ADR 0051](../adr/0051-give-the-administrator-authority-not-a-context.md), [ADR 0057](../adr/0057-the-trainers-own-surface-says-where-they-stand.md), [ADR 0078](../adr/0078-land-the-administrator-in-the-administration.md) |
