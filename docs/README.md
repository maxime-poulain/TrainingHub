# Bounded context guides

Use the [documentation conventions](conventions/README.md) for rule ownership, IDs,
evidence and migration from the current functional pages.

Classic DDD and DDD with CQRS share the same business rules and acceptance criteria.
Start with the overview. For an implementation, follow the rule IDs from the use case
to the acceptance criteria and check chapter 12 for differences between the two stacks.

The [four Catalog migration groups](Catalog/14-implementation-plan.md) are complete.
Use the [Catalog directory](Catalog/05-business-rules.md) to find each rule and its evidence.

The [Scheduling migration plan](Scheduling/14-implementation-plan.md) tracks each group.
See [actors, roles and access](Scheduling/business-rules/actors-roles-and-access.md),
[occurrences and recurrence](Scheduling/business-rules/occurrences-and-recurrence.md),
[availability, travel and calendars](Scheduling/business-rules/availability-travel-and-calendars.md),
[delivery, capacity, rooms and closures](Scheduling/business-rules/delivery-capacity-rooms-and-closures.md),
[Session lifecycle, publication and freeze](Scheduling/business-rules/session-lifecycle-publication-and-freeze.md),
[cancellation and shared notifications](Scheduling/business-rules/cancellation-and-shared-notifications.md),
[withdrawals triggered by Catalog](Scheduling/business-rules/withdrawals-triggered-by-catalog.md),
[Trainer replacement and continuity](Scheduling/business-rules/trainer-replacement-and-continuity.md),
[Enrollment, withdrawal and history](Scheduling/business-rules/enrollment-withdrawal-and-history.md),
[Seats, prerequisites and accommodations](Scheduling/business-rules/seats-prerequisites-and-accommodations.md),
[Waiting lists, invitations and transfers](Scheduling/business-rules/waiting-lists-invitations-and-transfers.md),
[Minimum enrollment and confirmation](Scheduling/business-rules/minimum-enrollment-and-confirmation.md),
[Pricing, refunds and departure](Scheduling/business-rules/pricing-refunds-and-departure.md),
[Rescheduling and pending dates](Scheduling/business-rules/rescheduling-and-pending-dates.md),
[Refusals, discipline and exclusions](Scheduling/business-rules/refusals-discipline-and-exclusions.md),
[Reminders and reconfirmation](Scheduling/business-rules/reminders-and-reconfirmation.md),
[Attendance and completion](Scheduling/business-rules/attendance-and-completion.md),
[Pauses and make-up sessions](Scheduling/business-rules/pauses-and-make-up-sessions.md),
[Evaluations and retention](Scheduling/business-rules/evaluations-and-retention.md),
[Surveys and responses](Scheduling/business-rules/surveys-and-responses.md) and
[Public reviews and moderation](Scheduling/business-rules/public-reviews-and-moderation.md) for the migrated groups.
The [functional register](functional/scheduling-rules.md) retains historical headings and open questions.

Educational Service Provision (ESP) covers the conditions under which Providers offer
free and paid educational services. Its overview describes the target model.
Payment includes [earlier discovery notes](Payment/notes/README.md).

## Suggested reading order

```mermaid
flowchart TD
    A["00–02 · Business discovery and vocabulary"] --> B["03–04 · Strategic design"]
    B --> C["05–06 · Business rules and use cases"]
    C --> D["07–10 · Tactical design"]
    D --> E["11–12 · Integration and architecture"]
    E --> F["13–14 · Acceptance criteria and delivery"]
```

## Chapters

| Chapter | Catalog | Educational Service Provision | Payment | Scheduling |
| --- | --- | --- | --- | --- |
| 00 | [Overview](Catalog/00-overview.md) | [Overview](EducationalServiceProvision/00-overview.md) | [Overview](Payment/00-overview.md) | [Overview](Scheduling/00-overview.md) |
| 01 | [Business domain](Catalog/01-business-domain.md) | [Business domain](EducationalServiceProvision/01-business-domain.md) | [Business domain](Payment/01-business-domain.md) | [Business domain](Scheduling/01-business-domain.md) |
| 02 | [Ubiquitous language](Catalog/02-ubiquitous-language.md) | [Ubiquitous language](EducationalServiceProvision/02-ubiquitous-language.md) | [Ubiquitous language](Payment/02-ubiquitous-language.md) | [Ubiquitous language](Scheduling/02-ubiquitous-language.md) |
| 03 | [Bounded context](Catalog/03-bounded-context.md) | [Bounded context](EducationalServiceProvision/03-bounded-context.md) | [Bounded context](Payment/03-bounded-context.md) | [Bounded context](Scheduling/03-bounded-context.md) |
| 04 | [Context mapping](Catalog/04-context-mapping.md) | [Context mapping](EducationalServiceProvision/04-context-mapping.md) | [Context mapping](Payment/04-context-mapping.md) | [Context mapping](Scheduling/04-context-mapping.md) |
| 05 | [Business rules](Catalog/05-business-rules.md) | [Business rules](EducationalServiceProvision/05-business-rules.md) | [Business rules](Payment/05-business-rules.md) | [Business rules](Scheduling/05-business-rules.md) |
| 06 | [Use cases](Catalog/06-use-cases.md) | [Use cases](EducationalServiceProvision/06-use-cases.md) | [Use cases](Payment/06-use-cases.md) | [Use cases](Scheduling/06-use-cases.md) |
| 07 | [Domain model](Catalog/07-domain-model.md) | [Domain model](EducationalServiceProvision/07-domain-model.md) | [Domain model](Payment/07-domain-model.md) | [Domain model](Scheduling/07-domain-model.md) |
| 08 | [Aggregates and invariants](Catalog/08-aggregates-and-invariants.md) | [Aggregates and invariants](EducationalServiceProvision/08-aggregates-and-invariants.md) | [Aggregates and invariants](Payment/08-aggregates-and-invariants.md) | [Aggregates and invariants](Scheduling/08-aggregates-and-invariants.md) |
| 09 | [Domain events](Catalog/09-domain-events.md) | [Domain events](EducationalServiceProvision/09-domain-events.md) | [Domain events](Payment/09-domain-events.md) | [Domain events](Scheduling/09-domain-events.md) |
| 10 | [State machines](Catalog/10-state-machines.md) | [State machines](EducationalServiceProvision/10-state-machines.md) | [State machines](Payment/10-state-machines.md) | [State machines](Scheduling/10-state-machines.md) |
| 11 | [Integration contracts](Catalog/11-integration-contracts.md) | [Integration contracts](EducationalServiceProvision/11-integration-contracts.md) | [Integration contracts](Payment/11-integration-contracts.md) | [Integration contracts](Scheduling/11-integration-contracts.md) |
| 12 | [Technical architecture](Catalog/12-technical-architecture.md) | [Technical architecture](EducationalServiceProvision/12-technical-architecture.md) | [Technical architecture](Payment/12-technical-architecture.md) | [Technical architecture](Scheduling/12-technical-architecture.md) |
| 13 | [Acceptance criteria](Catalog/13-acceptance-criteria.md) | [Acceptance criteria](EducationalServiceProvision/13-acceptance-criteria.md) | [Acceptance criteria](Payment/13-acceptance-criteria.md) | [Acceptance criteria](Scheduling/13-acceptance-criteria.md) |
| 14 | [Implementation plan](Catalog/14-implementation-plan.md) | [Implementation plan](EducationalServiceProvision/14-implementation-plan.md) | [Implementation plan](Payment/14-implementation-plan.md) | [Implementation plan](Scheduling/14-implementation-plan.md) |
| Decisions | [Catalog ADRs](Catalog/adr/README.md) | [Educational Service Provision ADRs](EducationalServiceProvision/adr/README.md) | [Payment ADRs](Payment/adr/README.md) | [Scheduling ADRs](Scheduling/adr/README.md) |
| Diagrams | [Catalog diagrams](Catalog/diagrams/README.md) | [Educational Service Provision diagrams](EducationalServiceProvision/diagrams/README.md) | [Payment diagrams](Payment/diagrams/README.md) | [Scheduling diagrams](Scheduling/diagrams/README.md) |

Keep each rule in its functional register until it moves to chapter 05.
Use stable IDs, statuses and
test citations as described in the [functional documentation guide](functional/README.md).
Record the reasons for architectural choices in local ADRs. Keep cross-context
decisions in the [repository index](adr/README.md).
