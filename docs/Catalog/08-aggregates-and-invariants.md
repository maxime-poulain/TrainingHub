# Catalog aggregates and invariants

Start with the [aggregate boundaries](../strategic-design/bounded-contexts.md#aggregates)
and [invariants](../strategic-design/bounded-contexts.md#invariants).

## One place left

The [capacity check](05-business-rules.md#quo-03-capacity-checks) spans a Trainer’s
catalog. Two different Trainings can compete for the same place. Checking either
Training in isolation cannot protect that place.

With one place left, at most one competing publication may take it. A rejected
publication leaves its draft unchanged. This holds even when different hosts
handle the requests. See [scenario 8](13-acceptance-criteria.md#publication-scenarios)
and the [quota lock](12-technical-architecture.md#quota-lock).

## Atomic edits

A change of content and publication state succeeds or fails together. An unsuccessful
return to draft must preserve the previous public content and state, including when
the proposed title conflicts with another Training. See [STA-09](05-business-rules.md#sta-09-save-and-change-status)
and [shared editing](12-technical-architecture.md#shared-editing).

## Unique titles

Within a Trainer’s catalog, two Trainings cannot hold the same title, even when
their capitalization differs. A transfer changes which catalog must satisfy
[TRG-02](05-business-rules.md#trg-02-title-uniqueness). Concurrent writes must
produce the same [duplicate-title refusal](05-business-rules.md#trg-04-concurrent-title-conflicts)
as a conflict detected before saving. See the [database constraint](12-technical-architecture.md#title-conflicts).
