# Scheduling integration contracts

## Withdrawals triggered by Catalog

[Catalog publishes seven facts](../Catalog/11-integration-contracts.md#fct-02-scheduling-consumers).
Scheduling handles six of them. Reinstatement has no consumer and does not restore canceled Sessions.

- [Receiving rules](business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) describe the effect of each fact.
- [Integration and concurrency](business-rules/withdrawals-triggered-by-catalog.md#integration-and-concurrency) cover ownership checks, retries and concurrent seat reservations.
- [Scenarios](acceptance-criteria/withdrawals-triggered-by-catalog.md) show when a Session continues and what Participants are told.

See the [migration plan](14-implementation-plan.md) for the final reconciliation.
