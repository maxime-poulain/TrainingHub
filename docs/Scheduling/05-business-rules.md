# Scheduling business rules

The guide holds 457 entries across [actors, roles and access](business-rules/actors-roles-and-access.md),
[occurrences and recurrence](business-rules/occurrences-and-recurrence.md),
[availability, travel and calendars](business-rules/availability-travel-and-calendars.md),
[delivery, capacity, rooms and closures](business-rules/delivery-capacity-rooms-and-closures.md),
[Session lifecycle, publication and freeze](business-rules/session-lifecycle-publication-and-freeze.md),
[cancellation and shared notifications](business-rules/cancellation-and-shared-notifications.md),
[withdrawals triggered by Catalog](business-rules/withdrawals-triggered-by-catalog.md),
[Trainer replacement and continuity](business-rules/trainer-replacement-and-continuity.md),
[Enrollment, withdrawal and history](business-rules/enrollment-withdrawal-and-history.md),
[Seats, prerequisites and accommodations](business-rules/seats-prerequisites-and-accommodations.md),
[Waiting lists, invitations and transfers](business-rules/waiting-lists-invitations-and-transfers.md),
[Minimum enrollment and confirmation](business-rules/minimum-enrollment-and-confirmation.md),
[Pricing, refunds and departure](business-rules/pricing-refunds-and-departure.md),
[Rescheduling and pending dates](business-rules/rescheduling-and-pending-dates.md),
[Refusals, discipline and exclusions](business-rules/refusals-discipline-and-exclusions.md),
[Reminders and reconfirmation](business-rules/reminders-and-reconfirmation.md),
[Attendance and completion](business-rules/attendance-and-completion.md),
[Pauses and make-up sessions](business-rules/pauses-and-make-up-sessions.md),
[Evaluations and retention](business-rules/evaluations-and-retention.md),
[Surveys and responses](business-rules/surveys-and-responses.md) and
[Public reviews and moderation](business-rules/public-reviews-and-moderation.md).
The [original register](../functional/scheduling-rules.md) preserves historical links. See the [migration plan](14-implementation-plan.md) for the completed reconciliation.

Keep historical IDs when moving rules. Reserve `SCH-BR-NNNN` for [new permanent rules](../conventions/artifact-identification.md#permanent-business-rule-ids).

## 02 · Actors, roles and access

- [`USR-01`, `USR-02`, `USR-03`, `USR-04`, `USR-05`, `USR-06`, `USR-14`](business-rules/actors-roles-and-access.md#account-and-trainer-identity)
- [`USR-08`, `USR-09`, `USR-13`, `USR-15`](business-rules/actors-roles-and-access.md#membership-and-enrollment)
- [`USR-10`, `USR-11`, `USR-12`, `USR-16`](business-rules/actors-roles-and-access.md#session-ownership-and-access)

## 03 · Occurrences and recurrence

- [`SES-01`, `SES-02`, `SES-03`, `SES-05`, `SES-21`](business-rules/occurrences-and-recurrence.md#sessions-and-individual-occurrences)
- [`SES-04`, `SES-06`, `SES-07`, `SES-22`, `SES-25`, `SES-26`](business-rules/occurrences-and-recurrence.md#brussels-dates-and-times)
- [`SES-09`, `SES-10`, `SES-11`, `SES-12`](business-rules/occurrences-and-recurrence.md#planning-and-calendar-commitments)
- [`SES-08`, `SES-23`, `SES-24`, `SES-27`](business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences)

## 04 · Availability, travel and calendars

- [`CAL-01`, `CAL-02`, `CAL-03`, `CAL-04`, `CAL-05`, `CAL-06`, `CAL-07`](business-rules/availability-travel-and-calendars.md#trainer-calendar)
- [`USR-17`, `USR-18`](business-rules/availability-travel-and-calendars.md#attendance-and-teaching)
- [`CAL-08`, `CAL-09`, `CAL-10`, `CAL-11`](business-rules/availability-travel-and-calendars.md#travel-and-unavailability)
- [`ENR-60`](business-rules/availability-travel-and-calendars.md#participant-travel)
- [`CAL-12`](business-rules/availability-travel-and-calendars.md#my-commitments)
- [`CAL-13`, `CAL-14`, `CAL-15`, `CAL-16`, `CAL-17`, `CAL-18`, `CAL-19`](business-rules/availability-travel-and-calendars.md#calendar-downloads)

## 05 · Delivery, capacity, rooms and closures

- [`DEL-01`, `DEL-02`, `DEL-03`, `DEL-04`, `DEL-10`, `DEL-16`, `DEL-17`](business-rules/delivery-capacity-rooms-and-closures.md#delivery-modes-and-places)
- [`DEL-05`, `DEL-06`, `DEL-07`, `DEL-08`, `DEL-09`, `DEL-15`, `DEL-18`](business-rules/delivery-capacity-rooms-and-closures.md#capacity-and-occupancy)
- [`DEL-11`, `DEL-13`, `DEL-14`](business-rules/delivery-capacity-rooms-and-closures.md#joining-details)
- [`DEL-12`, `NOT-19`](business-rules/delivery-capacity-rooms-and-closures.md#remote-access-changes)
- [`SES-28`, `SES-29`, `ENR-63`, `NOT-30`](business-rules/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes)
- [`SES-30`, `SES-31`, `SES-32`, `SES-33`, `SES-34`, `NOT-51`](business-rules/delivery-capacity-rooms-and-closures.md#room-closures)

## 06 · Session lifecycle, publication and freeze

- [`LIF-01`, `LIF-02`, `LIF-03`, `LIF-04`, `LIF-05`, `LIF-06`, `LIF-07`](business-rules/session-lifecycle-publication-and-freeze.md#session-transitions)
- [`LIF-08`, `LIF-09`, `LIF-10`, `LIF-11`, `LIF-12`, `LIF-13`, `LIF-14`, `LIF-18`](business-rules/session-lifecycle-publication-and-freeze.md#statuses-and-completion)
- [`LIF-15`, `LIF-16`, `LIF-17`](business-rules/session-lifecycle-publication-and-freeze.md#editing-and-reading-sessions)
- [`PUB-01`, `PUB-02`, `PUB-03`, `PUB-04`, `PUB-05`, `PUB-12`](business-rules/session-lifecycle-publication-and-freeze.md#publication-and-the-catalog)
- [`PUB-06`, `PUB-07`, `PUB-08`, `PUB-09`, `PUB-10`, `PUB-11`](business-rules/session-lifecycle-publication-and-freeze.md#enrollment-period-and-minimum)
- [`SES-13`, `SES-14`, `SES-15`, `SES-16`, `SES-17`, `SES-18`, `SES-19`, `SES-20`](business-rules/session-lifecycle-publication-and-freeze.md#freeze-after-first-enrollment)

## 07 · Cancellation and shared notifications

- [`CAN-01`, `CAN-02`, `CAN-03`, `CAN-04`, `CAN-05`, `CAN-06`](business-rules/cancellation-and-shared-notifications.md#session-cancellation)
- [`CAN-07`, `CAN-08`, `CAN-09`, `NOT-36`](business-rules/cancellation-and-shared-notifications.md#canceling-one-occurrence)
- [`NOT-01`, `NOT-03`, `NOT-04`, `NOT-06`, `NOT-08`](business-rules/cancellation-and-shared-notifications.md#recipients-and-confidentiality)
- [`NOT-02`, `NOT-09`, `NOT-10`, `NOT-13`, `NOT-14`, `NOT-18`](business-rules/cancellation-and-shared-notifications.md#notice-content)
- [`NOT-11`, `NOT-07`](business-rules/cancellation-and-shared-notifications.md#commit-and-retry)
- [`NOT-27`, `NOT-28`](business-rules/cancellation-and-shared-notifications.md#postponement-and-interruption)

## 08 · Withdrawals triggered by Catalog

- [`INT-01`, `INT-02`, `INT-03`, `INT-04`, `INT-05`, `INT-06`, `INT-07`](business-rules/withdrawals-triggered-by-catalog.md#catalog-facts)
- [`INT-10`, `INT-11`, `INT-12`](business-rules/withdrawals-triggered-by-catalog.md#sessions-kept-for-participants)
- [`INT-08`, `INT-09`, `INT-13`, `INT-14`, `INT-15`, `INT-16`, `INT-17`](business-rules/withdrawals-triggered-by-catalog.md#integration-and-concurrency)
- [`NOT-12`](business-rules/withdrawals-triggered-by-catalog.md#notice-of-continued-delivery)

## 09 · Trainer replacement and continuity

- [`USR-07`](business-rules/trainer-replacement-and-continuity.md#temporary-cover)
- [`SES-35`, `SES-36`, `SES-37`, `SES-38`](business-rules/trainer-replacement-and-continuity.md#requests-and-returns)
- [`NOT-31`, `NOT-33`](business-rules/trainer-replacement-and-continuity.md#participant-notices-and-teaching-autonomy)
- [`NOT-52`, `NOT-53`, `NOT-54`, `NOT-55`](business-rules/trainer-replacement-and-continuity.md#notices-to-trainers)

## 10 · Enrollment, withdrawal and history

- [`ENR-01`, `ENR-02`, `ENR-03`, `ENR-03a`, `ENR-04`, `ENR-09`, `ENR-17`, `ENR-18`, `ENR-41`](business-rules/enrollment-withdrawal-and-history.md#eligibility-and-uniqueness)
- [`ENR-05`, `ENR-06`, `ENR-13`, `ENR-16`](business-rules/enrollment-withdrawal-and-history.md#taking-a-seat)
- [`ENR-07`, `ENR-08`, `ENR-10`, `ENR-11`, `ENR-12`, `ENR-14`, `ENR-15`, `ENR-19`](business-rules/enrollment-withdrawal-and-history.md#withdrawal-and-enrollment-history)
- [`ENR-20`, `ENR-21`, `ENR-40`](business-rules/enrollment-withdrawal-and-history.md#account-erasure-and-session-cancellation)
- [`ENR-22`, `ENR-23`, `ENR-24`](business-rules/enrollment-withdrawal-and-history.md#offers-and-participant-lists)
- [`ENR-42`, `ENR-43`](business-rules/enrollment-withdrawal-and-history.md#activity-and-attendance)
- [`ENR-49`, `ENR-50`](business-rules/enrollment-withdrawal-and-history.md#agreed-title)
- [`ENR-25`, `NOT-15`, `NOT-16`, `NOT-17`](business-rules/enrollment-withdrawal-and-history.md#enrollment-and-withdrawal-notices)

## 11 · Seats, prerequisites and accommodations

- [`ENR-90`, `ENR-91`, `ENR-92`, `ENR-93`, `ENR-94`](business-rules/seats-prerequisites-and-accommodations.md#prerequisite-declarations)
- [`ENR-26`, `ENR-27`, `ENR-28`, `ENR-29`, `ENR-30`, `ENR-31`](business-rules/seats-prerequisites-and-accommodations.md#seat-changes-by-occurrence)
- [`ENR-32`, `ENR-33`, `ENR-34`, `NOT-24`, `NOT-25`](business-rules/seats-prerequisites-and-accommodations.md#seat-information-and-notices)
- [`ENR-85`, `ENR-86`, `ENR-87`, `ENR-88`](business-rules/seats-prerequisites-and-accommodations.md#consent-and-access-to-requests)
- [`ENR-89`, `NOT-45`, `NOT-46`](business-rules/seats-prerequisites-and-accommodations.md#room-changes-and-confidentiality)

## 12 · Waiting lists, invitations and transfers

- [`WAI-01`, `WAI-02`, `WAI-03`, `WAI-08`](business-rules/waiting-lists-invitations-and-transfers.md#joining-the-waiting-list)
- [`WAI-04`, `WAI-05`, `WAI-06`, `WAI-07`, `WAI-15`](business-rules/waiting-lists-invitations-and-transfers.md#offering-and-releasing-seats)
- [`WAI-09`, `WAI-10`, `WAI-11`](business-rules/waiting-lists-invitations-and-transfers.md#private-invitations-and-email)
- [`WAI-12`, `WAI-13`, `WAI-14`, `WAI-16`](business-rules/waiting-lists-invitations-and-transfers.md#priority-for-another-session)
- [`ENR-61`](business-rules/waiting-lists-invitations-and-transfers.md#late-invitations)
- [`ENR-62`](business-rules/waiting-lists-invitations-and-transfers.md#enrollment-transfers)

## 13 · Minimum enrollment and confirmation

- [`MIN-01`, `MIN-02`](business-rules/minimum-enrollment-and-confirmation.md#setting-the-minimum)
- [`MIN-03`, `MIN-04`, `MIN-05`, `MIN-06`, `MIN-07`, `MIN-08`](business-rules/minimum-enrollment-and-confirmation.md#decision-at-closing)
- [`MIN-09`, `MIN-10`, `MIN-12`](business-rules/minimum-enrollment-and-confirmation.md#delayed-settlement)
- [`MIN-11`, `MIN-13`](business-rules/minimum-enrollment-and-confirmation.md#notices-and-the-recorded-verdict)

## 14 · Pricing, refunds and departure

- [`FIN-01`, `FIN-02`, `FIN-03`, `FIN-17`, `FIN-18`](business-rules/pricing-refunds-and-departure.md#session-price-and-vat)
- [`FIN-05`, `FIN-06`, `FIN-19`, `FIN-20`, `FIN-21`](business-rules/pricing-refunds-and-departure.md#indicative-and-agreed-prices)
- [`FIN-07`, `FIN-08`, `FIN-09`, `FIN-10`, `FIN-11`, `FIN-12`, `FIN-13`, `FIN-16`, `FIN-25`](business-rules/pricing-refunds-and-departure.md#refund-calculation-and-delivery-evidence)
- [`FIN-14`, `FIN-26`, `FIN-27`, `FIN-29`](business-rules/pricing-refunds-and-departure.md#withdrawal-deadline-and-confirmation)
- [`FIN-22`, `FIN-28`](business-rules/pricing-refunds-and-departure.md#transfers-and-declined-occurrences)
- [`FIN-23`, `FIN-24`](business-rules/pricing-refunds-and-departure.md#refusal-and-exclusion)
- [`ENR-58`](business-rules/pricing-refunds-and-departure.md#permanent-departure)
- [`FIN-04`, `FIN-15`](business-rules/pricing-refunds-and-departure.md#withdrawn-pricing-rules)

## 15 · Rescheduling and pending dates

- [`RES-01`, `RES-02`, `RES-03`, `RES-04`, `RES-11`, `RES-12`, `RES-13`, `RES-15`](business-rules/rescheduling-and-pending-dates.md#when-an-occurrence-can-move)
- [`RES-05`, `RES-06`, `RES-07`, `RES-10`, `RES-16`, `RES-17`](business-rules/rescheduling-and-pending-dates.md#validating-the-new-slot)
- [`RES-08`, `RES-09`, `RES-14`](business-rules/rescheduling-and-pending-dates.md#history-and-confidential-notes)
- [`NOT-05`, `NOT-32`, `NOT-35`, `NOT-37`](business-rules/rescheduling-and-pending-dates.md#notices-for-dated-moves)
- [`ENR-52`, `ENR-53`, `ENR-54`, `ENR-55`](business-rules/rescheduling-and-pending-dates.md#enrollment-while-dates-are-pending)
- [`ENR-56`, `NOT-38`](business-rules/rescheduling-and-pending-dates.md#tracking-unresolved-dates)
- [`ENR-64`, `ENR-65`, `ENR-66`](business-rules/rescheduling-and-pending-dates.md#declining-a-moved-occurrence)

## 16 · Refusals, discipline and exclusions

- [`ENR-35`, `ENR-36`, `ENR-37`, `ENR-107`](business-rules/refusals-discipline-and-exclusions.md#refusal-before-the-first-start)
- [`ENR-38`, `ENR-39`](business-rules/refusals-discipline-and-exclusions.md#history-and-alerts)
- [`ENR-44`, `ENR-45`, `ENR-46`](business-rules/refusals-discipline-and-exclusions.md#authority-and-grounds-for-exclusion)
- [`ENR-47`, `ENR-105`](business-rules/refusals-discipline-and-exclusions.md#documents-and-signatures)
- [`ENR-48`](business-rules/refusals-discipline-and-exclusions.md#administrative-correction)

## 17 · Reminders and reconfirmation

- [`NOT-20`, `NOT-21`, `NOT-22`, `NOT-23`](business-rules/reminders-and-reconfirmation.md#occurrence-reminders)
- [`NOT-26`](business-rules/reminders-and-reconfirmation.md#reminder-delivery)
- [`ENR-59`, `NOT-34`](business-rules/reminders-and-reconfirmation.md#requesting-and-recording-reconfirmation)
- [`ENR-108`](business-rules/reminders-and-reconfirmation.md#withdrawal-during-reconfirmation)

## 18 · Attendance and completion

- [`ATT-04`, `ATT-08`, `ATT-14`, `ATT-15`, `ATT-16`, `ATT-19`, `ATT-22`, `ATT-24`](business-rules/attendance-and-completion.md#opening-a-sheet)
- [`ATT-01`, `ATT-02`, `ATT-03`, `ATT-05`, `ATT-06`, `ATT-26`, `ATT-32`](business-rules/attendance-and-completion.md#marks-and-recorded-time)
- [`ATT-13`, `ATT-27`, `ATT-28`, `ATT-31`](business-rules/attendance-and-completion.md#corrections-and-observations)
- [`ATT-29`, `ATT-30`](business-rules/attendance-and-completion.md#absence-reports-and-justification)
- [`ATT-09`, `ATT-11`, `ATT-20`, `ATT-21`, `ATT-25`](business-rules/attendance-and-completion.md#delivery-and-closure)
- [`ATT-07`, `ATT-10`, `ATT-12`, `ATT-18`](business-rules/attendance-and-completion.md#presumption-and-completion)
- [`ATT-17`, `ATT-23`](business-rules/attendance-and-completion.md#cancellation-and-interruption)
- [`ATT-33`, `ATT-34`, `ATT-35`, `ATT-36`, `ATT-37`](business-rules/attendance-and-completion.md#breaks-and-guest-attendance)
- [`ENR-51`, `ENR-57`](business-rules/attendance-and-completion.md#participant-records)

## 19 · Pauses and make-up sessions

- [`ENR-67`, `ENR-68`, `ENR-69`, `ENR-70`, `ENR-71`](business-rules/pauses-and-make-up-sessions.md#request-and-approval)
- [`ENR-72`, `ENR-73`](business-rules/pauses-and-make-up-sessions.md#early-return-and-termination)
- [`NOT-39`, `NOT-40`](business-rules/pauses-and-make-up-sessions.md#notices-during-a-break)
- [`ENR-74`, `ENR-75`, `ENR-76`, `ENR-77`, `ENR-81`, `ENR-103`, `ENR-106`](business-rules/pauses-and-make-up-sessions.md#eligibility-and-proposal)
- [`ENR-78`, `ENR-79`, `ENR-80`, `ENR-100`, `ENR-101`, `ENR-102`, `ENR-104`](business-rules/pauses-and-make-up-sessions.md#capacity-and-calendar-checks)
- [`ENR-82`, `ENR-83`, `ENR-84`](business-rules/pauses-and-make-up-sessions.md#withdrawal-and-cancellation)
- [`NOT-41`, `NOT-42`, `NOT-43`, `NOT-44`](business-rules/pauses-and-make-up-sessions.md#guest-and-trainer-notices)

## 20 · Evaluations and retention

- [`EVA-01`, `EVA-02`, `EVA-03`, `EVA-04`, `EVA-05`](business-rules/evaluations-and-retention.md#eligibility-and-scores)
- [`RET-01`, `RET-02`, `RET-03`, `RET-04`, `RET-05`](business-rules/evaluations-and-retention.md#visibility-and-cleanup)
- [`RET-06`, `RET-07`](business-rules/evaluations-and-retention.md#discipline-and-warnings)

## 21 · Surveys and responses

- [`ENR-95`, `NOT-29`, `NOT-49`, `NOT-50`](business-rules/surveys-and-responses.md#invitation-at-completion)
- [`NOT-56`](business-rules/surveys-and-responses.md#closing-reminder)
- [`ENR-96`, `ENR-98`, `ENR-109`, `ENR-110`, `ENR-129`](business-rules/surveys-and-responses.md#ratings-and-comments)
- [`ENR-111`, `ENR-112`, `ENR-113`, `ENR-114`](business-rules/surveys-and-responses.md#authorship-and-deletion)
- [`ENR-97`, `ENR-99`](business-rules/surveys-and-responses.md#withdrawn-survey-rules)

## 22 · Public reviews and moderation

- [`ENR-125`, `ENR-126`, `ENR-127`, `ENR-128`](business-rules/public-reviews-and-moderation.md#public-ratings-and-comments)
- [`ENR-115`, `ENR-116`, `ENR-123`](business-rules/public-reviews-and-moderation.md#reporting-a-comment)
- [`ENR-117`, `ENR-119`, `ENR-120`, `ENR-121`, `ENR-122`](business-rules/public-reviews-and-moderation.md#decisions-and-author-privacy)
- [`ENR-118`, `NOT-57`](business-rules/public-reviews-and-moderation.md#warnings-and-suspension)
