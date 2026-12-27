# 0163 — Serialize catalog growth per trainer

- **Status:** Accepted — amended by [0226](0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md): an edit that publishes takes the lock too, and creating a draft needs none
- **Date:** 2026-12-19

## Context

A trainer has nine trainings. Two requests count nine, then each adds a different title.
The unique title index admits both. The writes touch different rows, so no training's
version detects the race. Republishing and accepting a transfer can take the same last
place. The quota counts published and withheld trainings (ADRs 0050 and 0052).

## Decision

In both application styles, acquire a quota lock for the receiving trainer before
creation, republication or transfer. Keep the transaction open through the unit of work's
save and commit only on success. A refusal or exception disposes the uncommitted scope.

On SQL Server, take an update lock on the trainer's key. Even an empty catalog has that
key. Read the count in a subsequent statement so that under read committed snapshot
(ADR 0094) a waiting request sees the previous writer's commit. The count still comes
from the repository, and the domain still decides whether there is room.

## Consequences

Two writers for the same catalog can wait for one another. A second request finding
the catalog full receives the usual catalog or recipient capacity error. Other trainers
have independent keys. No profile is updated and no migration is needed. Editing a
training and freeing a place require no quota lock. The development seed builds one
new trainer inside its own transaction before other requests can see it.

## Alternatives considered

- Updating a trainer to bump its version would invalidate a profile ETag without a profile
  change and require a retry to distinguish a full catalog from another edit.
- An in-process lock would leave the two hosts and separate replicas uncoordinated.

## Verification

`EveryCatalogIncrease_ProtectsTheReceivingTrainersQuota` checks acquisition, the trainer
chosen and the order of the decision, save and commit in all six use cases.
`LockQuota_WithAnotherWriter_OnlyBlocksTheSameTrainer` uses two SQL Server connections
and a zero lock timeout. `TwoCreations_WithOnePlaceLeft_AdmitOnlyOneTitle` checks both
HTTP responses and the stored count on each host.
