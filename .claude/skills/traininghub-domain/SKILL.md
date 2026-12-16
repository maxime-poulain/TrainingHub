---
name: traininghub-domain
description: TrainingHub's own tactical DDD conventions for the domain both stacks share — value objects built through factories that answer a Result of their type, typed identifiers, sealed aggregates with private constructors, behaviors that all answer a Result and never hand data back, error codes owned by their aggregate, domain events, the present instant handed in, ports beside the aggregate, recorded domain services, specifications. Use it whenever you write, change or review anything in a *.Domain project or the kernel (an aggregate, an entity, a value object, an identifier, a domain event, an error code, a specification, a domain service, a port declared beside an aggregate), whenever a use case needs a new business rule or a new behavior on an aggregate, and whenever a command handler or an application service calls one, even when the request only describes a feature. Let it win wherever general DDD advice disagrees.
---

# TrainingHub domain

One domain serves both stacks: the layered host and the CQRS host call the same aggregates in
`src/Shared/Catalog/TrainingHub.Shared.Catalog.Domain` and
`src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain`, over the building blocks of the
kernel, `src/Shared/TrainingHub.Shared`. A rule written there is written once. Nearly every modeling
question has been decided in a record under `docs/adr/` or in the README's domain model section and
is held by an architecture rule, so the work is to find the decision and follow its neighbors.

## How this skill relates to general DDD advice

General DDD knowledge is welcome for finding the aggregate a rule belongs to and for naming things
in the language of the business. Several decisions here differ from what a general guide teaches.
Do not "fix" them:

- **A business refusal is a `Result`, never an exception.** An exception is for a programming
  error, such as a null argument.
- **Every behavior that changes an aggregate answers a `Result`**, even one nothing can refuse
  today, and no behavior hands data back.
- **No domain service by default.** A fact the aggregate lacks comes to it through a port declared
  beside it, and the aggregate decides (ADR 0030). A domain service exists only by record.
- **One use case may change a session and its trainer's calendar together**, through one recorded
  domain service (ADR 0117). "One aggregate per transaction" is not the rule here.
- **The domain is handed the present instant and never reads a clock** (ADR 0113).
- **A specification names a business rule or does not exist.** There is no query language built on
  specifications (ADR 0028).
- **Classes are sealed unless inheritance is a decision** (ADR 0014).

When a general finding contradicts one of these, the change is a new record that amends the old
one, never a quiet edit.

## The method

1. **Find the aggregate that owns the rule, in its own context.** A rule about a session is not
   written in the Catalog. What another context owns is named by value and asked through a port.
2. **Give every value a type.** A behavior takes value objects and typed identifiers, never a
   `string`, a `Guid` or an object shaped like a request. Read
   `references/values-and-identifiers.md`.
3. **Write the behavior on the aggregate, and make it answer a `Result`.** Guard, check every rule,
   then change, raise the fact, and answer. Read `references/aggregates.md` before writing or
   changing any behavior; it holds the rule on return types and how to write one nothing refuses.
4. **Bring what the aggregate lacks to it.** A fact through a port beside the aggregate; a decision
   with no home through a recorded domain service. Read `references/beyond-one-aggregate.md`.
5. **Prove it in the domain's own test project**, the refusal and the success, with the builders
   and the `Result` assertions already there.

## Before calling it done

- Every behavior added or changed on an aggregate answers `Result` or `Task<Result>`. None answers
  `void`, a value or the aggregate.
- No public constructor, no public setter, no mutable collection handed out, no reference to
  another aggregate; every new class is sealed.
- Every value object has one private constructor and a factory answering `Result<T>`.
- Every refusal carries a code declared on its aggregate's `*ErrorCodes` holder, prefixed with the
  aggregate's name, and a message that is a sentence.
- Nothing is changed before the last check has passed. A fact is raised only for what changed.
- No clock is read in a domain project: the behavior takes `DateTimeOffset now`.
- No new `*Service` in the domain without its record and its pin.
- Every caller uses the answer, with `Match`, `MatchAsync`, `Bind` or `Switch`. None drops it.
- Facts in the domain test project cover each refusal and the success, with AwesomeAssertions.
- XML documentation on every public member, a clean Release build with zero warnings and the
  architecture suite green. If a decision changed, a new record, its row in `docs/adr/README.md`
  and the rule that holds it.
