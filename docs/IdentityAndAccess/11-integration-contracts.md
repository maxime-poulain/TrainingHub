# Identity & Access integration contracts

## Account queries

Catalog and Scheduling use [account query ports](12-technical-architecture.md#account-queries-and-the-outbox)
to read verification, identity and language information. Follow the [context map](04-context-mapping.md)
for each consumer. The account identifier links a Member to a Trainer while Catalog owns Trainer standing.

## Account erasure

Identity & Access records the erasure in the [same transaction as the account change](12-technical-architecture.md#account-queries-and-the-outbox).
The [erasure rules](business-rules/account-erasure.md#erasure-transaction-and-downstream-effects)
distinguish the local transaction from the work Catalog and Scheduling complete afterward.
[Scheduling](../Scheduling/11-integration-contracts.md#identity-and-account-erasure) releases eligible seats
and deletes survey answers. See [retention after erasure](business-rules/account-erasure.md#reuse-and-retention)
for the history that remains.

## Notices and languages

The [notice matrix](business-rules/account-notifications.md#notice-matrix) identifies the trigger,
recipient and language for each message. The welcome goes to the Trainer's contact address
in the [account's recorded language](business-rules/languages.md#notices-and-api-responses).
[Delivery guarantees](business-rules/account-notifications.md#silent-actions-and-delivery-guarantees)
explain why the outbox can deliver a message more than once.

## Browser and API

The [browser session](business-rules/browser-session.md#session-cookie-and-api-requests) keeps the token
at the BFF. The [API enforces access](12-technical-architecture.md#browser-sessions-and-api-authorization)
according to the [seven policies](business-rules/roles-and-authorization.md#policy-matrix).
