# Scheduling overview

Scheduling covers the planning and delivery of Training Sessions, from the first
Occurrence on a Trainer’s calendar through Enrollment, attendance and feedback.
Classic DDD and DDD with CQRS share the same rules. The [functional register](../functional/scheduling-rules.md) retains historical headings and decision history.

## Find a decision

- Look up a [business rule](05-business-rules.md) or an [acceptance scenario](13-acceptance-criteria.md) by its historical ID.
- Trace [integration contracts](11-integration-contracts.md) to the [technical architecture](12-technical-architecture.md) and its ADRs.
- Compare [settled questions](../functional/scheduling-rules.md#settled-questions) with [reversed decisions](../functional/scheduling-rules.md#decisions-reversed-since-the-first-register).
- Check [open questions](../functional/scheduling-rules.md#open-questions) before treating a proposal as current behavior.
- Follow the [migration plan](14-implementation-plan.md) for the completed reconciliation and the [guide index](../README.md#chapters) for all chapters.

This guide tracks the existing Scheduling boundary. Proposed changes involving
Educational Service Provision or Payment require separate decisions.
