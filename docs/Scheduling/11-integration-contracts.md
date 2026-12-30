# Scheduling integration contracts

## Withdrawals triggered by Catalog

[Catalog publishes seven facts](../Catalog/11-integration-contracts.md#fct-02-scheduling-consumers).
Scheduling handles six of them. Reinstatement has no consumer and does not restore canceled Sessions.

- [Receiving rules](business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) describe the effect of each fact.
- [Integration and concurrency](business-rules/withdrawals-triggered-by-catalog.md#integration-and-concurrency) cover ownership checks, retries and concurrent seat reservations.
- [Scenarios](acceptance-criteria/withdrawals-triggered-by-catalog.md) show when a Session continues and what Participants are told.

The [Scheduling unit of work](12-technical-architecture.md#planning-and-persistence)
commits the local response. A transfer requires a fresh ownership check at delivery.

## Catalog queries and public pages

Scheduling asks the Catalog about ownership and availability through
[shared ports](12-technical-architecture.md#shared-model-and-dependency-boundaries).
The [query decisions](12-technical-architecture.md#catalog-queries-and-public-reads)
distinguish values read once from conditions checked each time.

| Interaction | What Scheduling does |
|---|---|
| Session creation | Reads the indicative price once. The [Session price](business-rules/pricing-refunds-and-departure.md#indicative-and-agreed-prices) belongs to Scheduling. |
| Enrollment | Keeps the [agreed title](business-rules/enrollment-withdrawal-and-history.md#agreed-title) even if the Training is renamed. |
| Public reviews | Checks whether the Catalog page is public before serving [ratings and comments](business-rules/public-reviews-and-moderation.md#public-ratings-and-comments). |

## Identity and account erasure

[Identity & Access](../strategic-design/context-map.md#identity--access--scheduling)
supplies account verification and recipient details. An account ID and a Trainer ID
have [different roles](12-technical-architecture.md#shared-model-and-dependency-boundaries).

Scheduling consumes `AccountErasedIntegrationEvent` to release
[seats before the Session starts](business-rules/enrollment-withdrawal-and-history.md#account-erasure-and-session-cancellation)
and delete [survey answers](business-rules/surveys-and-responses.md#authorship-and-deletion).
[Participant retention](../functional/participant-retention.md) describes the separate
deadlines for unlinking retained history.

## Notifications and delivery

The [outbox](12-technical-architecture.md#domain-events-and-the-outbox) records
integration facts in the same commit as the change. The
[notification contracts](../strategic-design/context-map.md#training-catalog--notification)
identify what crosses the boundary. A cancellation carries its cause and keeps the
private note out of the message. Recipients are resolved at delivery.

[Reminder ledgers](12-technical-architecture.md#reminder-delivery) prevent repeated
staging. For [attendance reconfirmation](business-rules/reminders-and-reconfirmation.md#requesting-and-recording-reconfirmation),
the consumer checks the Enrollment and first class schedule revision again before sending.
