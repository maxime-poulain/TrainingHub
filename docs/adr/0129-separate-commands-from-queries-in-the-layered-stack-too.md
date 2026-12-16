# 0129 — Separate commands from queries in the layered stack too

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

Bertrand Meyer's command–query separation asks every method to do one of two things: change the
state of the system, or answer a question about it — never both. Asking a question should not
change the answer. It makes one exception, and only one: a creation answers what it created, since
nothing else could hand it back.

Most of this repository already held the principle, by construction and by rule:

- **The CQRS stack.** A command answers a bare `Result`, and what it changed is read back through a
  query (`EveryCommand_AnswersWithABareResult`). Its controllers dispatch the command, then a query.
- **The domain.** An aggregate answers whether a change was allowed and is not a way of reading
  state (`NoAggregate_ReturnsData`). A recorded domain service answers a bare `Result` (ADR 0036,
  ADR 0117). A factory answers what it creates, and so does `EnrollmentDomainService.EnrollAsync`,
  which creates an enrollment: Meyer's exception, taken where it belongs.

The layered stack did not. Fourteen of its application service methods wrote, then answered the
DTO of what they had written:

- `TrainingSessionApplicationService`: `CreateAsync`, `PlanOccurrenceAsync`, `ChangeDeliveryAsync`,
  `ChangeEnrollmentPeriodAsync`, `ChangeMinimumParticipantsAsync`, `ChangePriceAsync`,
  `ChangeOccurrenceScheduleAsync`, `RemoveOccurrenceAsync`;
- `EnrollmentApplicationService.EnrollAsync`;
- `TrainingApplicationService`: `CreateAsync`, `EditAsync`;
- `TrainerApplicationService`: `CreateAsync`, `EditAsync`, `SetPhotoAsync`.

No record chose that, and no rule saw it. Its cost was the comparison this repository exists to
make. The two stacks are meant to differ in how a use case is organized — a method on a service
against a message through a dispatcher — and they differed in what a use case means as well. The
same HTTP edit answered, in one host, the aggregate projected from memory before anybody read it
back and, in the other, the session as a reader reads it.

## Decision

**The layered stack separates commands from queries too: the principle, without the vocabulary,
and with Meyer's one exception for creations.**

- **A use case named by a creation verb answers the identifier of what it created, one named by a
  retrieval verb answers a value, and every other use case answers a bare Result.** The verb a
  use case begins with is what it promises, and what it answers is held to that promise.
- **A change answers a bare `Result`**: that the change was made, or why it was refused, and
  nothing else. Nine of the fourteen are changes: the six that describe a session or move or remove
  one of its occurrences, the two edits of a training and of a trainer's profile, and the photo.
  What a change made is read back by the controller through the service's own read,
  `GetByIdAsync`, as the CQRS controller dispatches a query after its command. The `ETag` it answers
  is the version of the row a reader reads.
- **A creation answers `Result<Guid>`, the identifier of what it created.** The other five create:
  a training, a trainer, a session, an enrollment, an occurrence. The identifier is minted by the
  domain's own identifier type — `TrainingSessionId.Generate()` — and nowhere else; the controller
  answers `201 Created` with it. A creation answers the identity, never the object: inside the
  domain the factory hands the aggregate to the use case, which stages and saves it; at the edge of
  the application layer what crosses is the identifier, and the state is read like any other.
- **The creation verbs are a closed list: `Create`, `Enroll`, `Plan`.** `Create` where the domain
  says it. A member *enrolls* and a trainer *plans* an occurrence: the ubiquitous language has its
  own word for those two creations (ADR 0127, ADR 0117), and the code keeps it. A new verb is added
  to the list where a creation is named otherwise by the domain, and argued there.
- **A read answers a value** — a DTO, a page of them, or a `Result` carrying one where the read can
  be refused, as a session that is not the caller's is not found. It is named with the retrieval
  verbs ADR 0081 gave the CQRS queries — `Get`, `Search`, `Retrieve`, `List`, `Find` — which every
  read of the layered stack already used.
- **No command and no query.** The layered stack keeps its services, one per aggregate, its method
  names, and its `*Request` and `*Dto`.
- **The CQRS stack keeps its own answer to a creation.** A CQRS creation command carries the
  identifier it creates under and answers a bare `Result`, which is how a message that answers
  nothing can still be addressed. That is the one difference between the stacks this record
  keeps: the same question, answered in each style's own idiom.
- **The scope is the layered application services.** The domain already holds the principle, and
  the helpers both stacks' use cases go through — `OwnTrainingSessionChange`, `EnrollmentChange` —
  hand an aggregate back to the use case that called them, inside the application layer. They are
  steps of a use case, not use cases, and they stay as they are.

## Consequences

- **Both stacks mean the same thing by a change and by a read.** What remains between them is the
  form — a method call against a dispatched message, a service per aggregate against a folder per
  use case — and how a creation reports its identity.
- **The HTTP contract does not move.** Every status, body, `Location` and `ETag` is what it was, so
  the generated clients, the Blazor screens and the integration facts run by both hosts are
  untouched. The creation endpoints already answered the identifier alone.
- **A successful change costs one read more in the layered stack**, as it already did in the CQRS
  one. The read is by primary key, after a write that loaded the same row.
- **Starting a draft became one step both stacks call.** Once both creations stopped answering a
  DTO, their bodies were the same lines, so both now go through
  `OwnTrainingSessionChange.StartDraftAsync`, which takes the identifier its caller minted. The
  rule that holds ADR 0125 follows the suggested price to that step and requires both creations to
  go through it.
- **The application tests judge what was stored**, read back through the use case by the identifier
  a creation answered, or captured where the repository is a mock, rather than the copy the write
  used to hand back.

## Alternatives considered

- **Leave the layered stack as it was, as the contrast between the two styles.** Rejected: the
  contrast this repository shows is how use cases are organized. A semantic difference nobody
  recorded made the comparison unfair rather than instructive, and it was a drift, not a choice.
- **Let a creation answer nothing, its identifier carried by its request** — what each CQRS command
  does. Rejected for the layered stack: the identifier would be minted by an input object of the
  application layer, when the identity of an aggregate is the domain's to give, and the layered
  stack has no message that needs to be addressable before it runs.
- **Let a creation answer the DTO of what it created.** Rejected: the caller needs an address, and a
  projection built inside the write is the read in disguise this record removes.
- **Name every creation `Create…`.** It would make the rule a single prefix. Rejected: a member does
  not create an enrollment, they enroll, and a trainer plans an occurrence. The closed list keeps the
  rule as strict and the code in the business's words.
- **Move the creations into classes of their own, whose methods may answer a value.** It would let
  the rule read the type rather than the verb. Rejected: a class that checks ownership, calls the
  domain's factory, stages and commits is not a factory in the domain's sense, and the repository
  already uses the word for builders of value objects; it would also split each service in two,
  which is the step towards CQRS without a dispatcher the next alternative refuses, and planning an
  occurrence would sit badly there, since it changes a session that exists.
- **Split each layered service into a command service and a query service.** Rejected: that is
  CQRS without the dispatcher. The layered stack would stop being the second style it is here to
  show.
- **Read back inside the service and keep the signatures.** Rejected: the method would still change
  state and answer it, which is the mixing this record removes, merely moved one line down.

## Verification

- `EveryLayeredUseCase_AnswersWhatItsVerbSays` reads every public method of a layered
  `*ApplicationService` and holds what it answers to the verb it begins with. Each branch was made
  to fail by adding to `TrainingSessionApplicationService` a method that breaks it: a
  `CreateCopyAsync` answering a bare `Result`, a `GetNothingAsync` answering a bare `Result`, and a
  `ChangeDeliveryAndAnswerAsync` answering `Task<Result<TrainingSessionDto>>`, the shape the
  fourteen methods had.
- The layered application suites create, plan, enroll, describe and move through the use case, then
  read the result back through the use case's own read by the identifier a creation answered, or
  capture the aggregate the repository was handed.
- The HTTP facts in the TestKit, run by both hosts, are unchanged and still answer the same
  statuses and bodies.
