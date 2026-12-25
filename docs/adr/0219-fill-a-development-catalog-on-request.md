# 0219 — Fill a development catalog on request

- **Status:** Accepted
- **Amends:** [0062](0062-let-the-proxy-forward-one-family-of-paths-without-a-token.md), [0079](0079-build-the-development-catalog-with-the-domain.md), [0163](0163-serialize-catalog-growth-per-trainer.md)
- **Date:** 2026-12-25

## Context

ADR 0079 fills a development database at start-up with a written catalog of a fixed size. It is
idempotent: a second run creates nothing. A developer who wants more people while a host is running,
to fill a page or to try a volume, has no way to ask for them.

## Decision

**`POST /DevelopmentCatalog` adds the number of made-up trainers it is asked for, each with one to
four trainings, on both hosts, and exists in Development alone.**

- **The route does not exist elsewhere.** A controller marked `DevelopmentOnly` is removed from the
  application model outside Development, and while the OpenAPI document is produced, so the
  published client gains no method. `AddDevelopmentOnlyControllers` is called by both hosts.
- **It is anonymous.** It derives from `AnonymousControllerBase`, so the proxy forwards
  `/api/DevelopmentCatalog` without a token. Behind it, outside Development, the API answers 404.
- **The domain builds everything.** Each trainer goes through `Trainer.Create` and each training
  through `Training.CreateAsync`, from the corpus of ADR 0079.
- **Each call adds new people.** Account names end in a random suffix. Each account is confirmed
  and takes the password `DevelopmentData:Password` names.
- **One transaction per trainer, and no quota lock.** The trainer is invisible to every other
  request until the transaction commits, so nobody can race for their quota.
- **The two stacks keep their styles.** A layered application service and a CQRS command share the
  generation step, `DevelopmentCatalogGeneration`.

## Consequences

- A developer fills a running database with one request.
- A failure part way keeps the trainers already written.
- Each trainer's welcome email is committed to the outbox. Without a mail relay (ADR 0217) those
  messages wait, and `/health/ready` reports it.
- The request is synchronous, so the count is bounded at 200.
- A host wrongly run as Development exposes an anonymous write. It already exposes accounts with
  committed passwords (ADR 0051), so this adds no new class of risk.

## Alternatives considered

**Raise `DevelopmentData:Trainings` and restart.** No new code. Rejected: the seeder is
deterministic and idempotent, and asking for more needs a restart.

**Ask for the administrator's token.** Safer on a shared machine. Rejected: the route exists only on
a developer's machine, and signing in first is friction on a tool meant to save some.

**Refuse inside the action outside Development.** One condition. Rejected: the route would still be
published, and one deleted line would open it.

## Verification

`TheDevelopmentEndpoints_ExistInDevelopmentAlone` requires `DevelopmentOnly` on every development
controller and the registration in both hosts. It was made to fail by removing the attribute from
the layered controller. `DevelopmentOnlyControllersTests` proves that the registration removes the
marked controllers outside Development and keeps them in it. `DevelopmentCatalogTest` in the shared
TestKit sends the request to both hosts.
