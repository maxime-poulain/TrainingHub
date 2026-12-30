# Catalog technical architecture

## Quota lock

Classic DDD and DDD with CQRS serialize competing writes for the receiving Trainer.
The transaction takes the Trainer’s quota lock before counting and holds it through
commit. A competing writer for that Trainer waits and counts again after the first
transaction finishes. The two requests can arrive at different hosts.

Creating a draft and edits that do not publish neither acquire nor wait for this
lock. [ADR 0163](../adr/0163-serialize-catalog-growth-per-trainer.md) explains
the SQL Server choice. [ADR 0226](../adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)
amends the creation and edit paths. See [QUO-03](05-business-rules.md#quo-03-capacity-checks)
for the operations involved and the [invariant](08-aggregates-and-invariants.md#one-place-left)
for the outcome under contention.

## Shared editing

Both application styles use `TrainingEdition` to coordinate [STA-09](05-business-rules.md#sta-09-save-and-change-status).
Its `Publishes` check identifies an edit that enters the public catalog and needs
the quota lock. Both stacks save only on success. The two refusal tests listed
under STA-09 check the same duplicate-title case in the application service and
the command handler.
